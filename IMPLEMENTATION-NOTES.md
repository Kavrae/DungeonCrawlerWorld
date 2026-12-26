# Implementation Notes

Durable facts about landed work that don't belong in `TODO.md` (open items only) or a `PLAN-*.md`
(pre-execution design). One section per topic, terse bullets, file/type names over prose. Append new
topics; don't duplicate what a `PLAN-*.md` already records in full (link to it instead).

## Game

### Actions/Effect framework, Scrolls, Wands

- `Game/Effects/` (entries in `Entries/`; the action-only ones stay in `Game/Modules/Actions/Effects/`): `Effect` (composable `IEffectEntry` list -- `DirectDamage`,
  `DirectHeal`, `DirectManaRestore`, `HotkeyExpansionGrant`, `StatusEffectGrant`, `StatModifierGrant`,
  `ChainedEffect`, `AuraSourceGrant`) + `IActionActivator` (`PotionActivator`/`ScrollActivator`/
  `WandActivator`/`SpellActivator`) replaced the old `AbilityEffect`/`ConsumableEffect` split.
- `TargetShape.Adjacent | TargetShape.Self` = Adjacent's ring + the caster's own tile, used so a
  `Tag.Self` scroll/spell can resolve a manual click on the caster's own tile (plain `Adjacent`
  excludes it). `TargetShape` is a `[Flags]` enum specifically so this composes instead of needing
  a dedicated `AdjacentWithSelf` value (retired) -- see `TargetShapeResolver`'s own doc comment.
- `ScrollScalingEffects` scales Range/AreaSize/duration by caster Intelligence (100% @1 -> 400% @300).
- `ScrollMasteryEffects`: 200 uses of scrolls sharing a `SpellId` permanently grants that spell
  (`ActionCatalog` lookup, else synthesized from the scroll's `ItemDefinition`).
- `AuraSourceGrant`: permanent flip-toggle (`DurationFrames: null`, `AuraSourceEffects.Toggle`) or
  timed grant-refresh (`AuraSourceEffects.Apply` + `AuraSourceExpiryComponent`/System). Always targets
  `context.TargetEntityId` -- no separate Source/Target field (tried, removed); self-targeting is a
  Self-shaped `TargetingSpec` instead.
- `WandActivator`: per-instance `Charges`/`MaxCharges` fixed at grant off Intelligence
  (`WandGrantEffects`), ticks down via `InventoryActions.MoveOneUnit` -- the first
  per-unit item state. Forced item-hotkey binding to key by `StackInstanceId`, not
  `ItemDefinitionId`. No Equipment gate (doesn't exist yet).
- `ActionInstanceComponent.Override: ActionDefinition?` replaced the old bare `DamageAmount: ushort`,
  mirroring `InventoryItemStackComponent.Override`'s shape/resolution pattern -- a full nullable clone
  of the catalog definition (any field, not just damage), resolved via
  `ActionInstanceQueries.TryResolveEffectiveAction` (Override if set, else `ActionCatalog.TryGet`).
  `ActionActivationSystem`/`DelayedActionSystem` resolve `instance` first, then the effective `action`
  off it -- `ActivationEffectResolver.Apply` no longer takes `instance` at all, and
  `EffectContext.DamageOverride` is gone (a fixed value is now just `DirectDamage` with
  `MinFlatDamage == MaxFlatDamage` baked into the granted `Override`, built via
  `ActionOverrideEffects.OverrideFlatDamage` so a targeted `with` on the matched entry can't silently
  drop unrelated fields, e.g. Magic Missile's `BodyPart: BodyPartTargeting.Of(BodyPartType.Head)`).
  `PendingActionActivationComponent` needed no change -- same as Items, it only ever carried an
  identity reference.

### Move inventory items to hotbar

`ItemHotkeyBindingComponent` + `ItemActivationSystem`/`ActionTargetingController` arm/target/
confirm/double-tap path, keyed by `StackInstanceId`. Click-and-drag assignment from the grid landed too.

### Melee attack

Shares `ActionLockComponent` with movement (tactical move-vs-attack tradeoff). Targets any entity in
Adjacent's footprint including non-Blocking (Tiny/Phasing, no-health) -- enables status effects on
otherwise-immortal entities. `QuickAttackAction` (renamed from `PunchAction`) is the concrete case;
every race uses it via `TestCombatBehaviorSystem`, which now also randomly picks `PowerAttackAction`
instead (see Combat Overhaul: Dodge below).

### Combat Overhaul: Dodge

Core mechanic landed per `TODO.md`'s own section (still open there: Block/Counterspell, the
AdvancedDodge buff, and independently validating the 0.5s-1.0s window against Dark Souls 3/other
games' own dodge timings -- the numbers used are TODO.md's own, not independently researched).

- Three default actions every race grants (`Game/Modules/Actions/Definitions/DirectActions/`):
  `QuickAttackAction` (Immediate, replaces `PunchAction` in place, same catalog `Id`, default R key),
  `PowerAttackAction` (new, `Delayed`, 1s windup, default Q key), `DodgeAction` (new, `FreeCast`,
  paid for in movement time, default F key). All three tagged `Dodgeable` except Magic Missile/AOE-style
  effects, which stay untagged (undodgeable) -- `Tag.Dodgeable` gates `ActivationEffectResolver.Apply`'s
  per-occupant skip against a target holding `DodgingComponent`. Dodge costs its user a
  step's movement cooldown and never touches the action lock (since 2026-12-23: "Movement on its own cooldown"; before
  that a cooldown as long as the action lock, and a flat 4 s until 2026-11-20). A `FreeCastLockMultiplier` seam on
  `ActionTiming` was tried and removed.
- Dodge for a caster of any footprint (2026-11-20): an aimed tile means a step of the whole footprint one tile
  toward it, each axis -1..1 by which side of the footprint it lies on, and a tile inside the footprint a dodge
  in place -- one rule, `Presentation.UI.DodgeFootprint.StepDirection`, read by the queued step (refused where
  `PlayerCommands.CanStepToward` refuses it). Each WASD key names a direction on the screen (`ScreenDirection`), which
  the camera's projection makes a map step (`ScreenDirectionSteps.StepOf`), as movement's keys do; a step aims at
  `DodgeFootprint.SideTile`: the middle of that side, the first of the two middles (left, or upper) for an even
  size. Dodge's record kept its `TargetingSpec` (SingleTarget, range 1, at the path end): its range band is
  already measured from the whole footprint, footprint included, so it resolves to the footprint and its ring; only the anchor-relative filter
  and step were wrong (since 2026-11-12, when Dodge was restricted to the tiles movement could take). No NPC
  aims Dodge.
- `DodgingComponent`/`DodgeExpirySystem` (`Game/Modules/Actions/Components|Systems/`): a short,
  Dexterity-scaled immunity window (`DodgeEffects.ComputeWindowFrames`, 0.5s @ Dex 1 -> 1.0s @ Dex 300,
  `AbilityScoreMath.Lerp` low-to-high since more Dexterity is the benefit here) granted by
  `DodgeActivation` (`DodgeAction`'s sole effect). Rendered as a light green inner-fade glow framing
  the entity's own footprint (`MapWindow`, `GlowRenderer.Draw(..., GlowMode.InteriorFade,
  alphaMultiplier: 2)` -- boosted past the default ring alpha, which read as too subtle for a
  status cue this brief -- the same ring technique `DrawSelectedTileGlow` already uses) while active
  -- a sprite-opacity fade was tried first and read as the entity vanishing outright rather than as a
  status cue (confirmed live). A third, deeper bug briefly made the glow not appear *at all* even
  after the opacity->glow switch, for directional dodges specifically: `ActivationEffectResolver.Apply`
  only ever invokes an action's effects against entities `IMapQuery.GetOccupantEntityIdsAt` finds
  occupying the *resolved target tile* -- but the caster's step only goes through
  `MovementComponent.NextMapPosition` (see below), so at the moment `ActionActivationSystem` processes
  the FreeCast activation, that destination tile is still empty; the occupant loop found nobody there
  and `DodgeActivation` never ran, so `DodgingComponent` was never granted (self-dodge in place was
  unaffected, since its target tile is always the caster's own current, occupied tile). Fixed with two
  changes: `ActionTargetingController.QueueActionActivation` now stores the caster's own *current*
  tile as `PendingActionActivationComponent.TargetTiles` for Dodge specifically (guaranteed occupied),
  while the step's destination travels separately (`PlayerCommands`, see "Input buffering, instant
  Dodge, and Stagger"); and
  `DodgeActivation.Apply` now reads/writes `context.SourceEntityId` instead of `context.TargetEntityId`
  so the grant always lands on the actual caster even if another entity happens to share that tile
  (e.g. a co-located Tiny/Phasing occupant).
- `Engine/Math/TargetShape` is now `[Flags]` (`AdjacentWithSelf` retired -> `Adjacent | Self`, see the
  Actions section above) and `TargetingSpec` gained `Metric: DistanceMetric` (Manhattan/Chebyshev,
  `SingleTarget`-only). `DodgeAction`'s own targeting -- `SingleTarget` + `Metric.Chebyshev` + `Range: 1`
  -- is "pick exactly one tile out of the caster's own 3x3 block," resolved at confirm time by
  `ActionTargetingController`, whose step goes through `MovementComponent.NextMapPosition` -- the exact
  same path ordinary WASD movement uses, written by `PlayerCommands` -- rather than being applied
  directly. Two confirmed bugs both came from an earlier version that called
  `World.MoveEntity` directly instead: (1) `World.MoveEntity`/`MoveEntityUnchecked` only ever update
  `Map`'s own occupancy index, never the mover's `TransformComponent.Position` (that's the caller's own
  job; `MovementSystem.TryMoveToNextMapPosition` does this itself, separately) -- skipping it desynced
  the two and made the player's sprite vanish entirely after a directional Dodge (`MapWindow.
  DrawPrimaryOccupant` only draws from the tile `TransformComponent.Position` still names). (2) calling
  `World.MoveEntity` directly bypassed `NextMapPosition` entirely, so any *already*-queued ordinary-
  movement destination (e.g. mid-stride from rapid WASD just before dodging) went stale and unresolved --
  `MovementSystem` would later "catch up" on it and move the player right back, reading as the dodge
  silently reverting. Routing through the one shared `NextMapPosition` queue instead of a second,
  uncoordinated move path fixes both: there is only ever one pending destination, whichever was set most
  recently, and `MovementSystem`'s own occupancy/wall/diagonal-corner validation covers "dodge in place
  if occupied" for free. The step waits for neither the action lock nor
  the movement cooldown ("Movement on its own cooldown"). `TargetShapeResolver
  .Resolve` also gained a verified redundant-resolve shortcut (`SingleTarget <= Line <= Cone` for the
  same origin/cursorTile/Range, once `ResolveCone`'s extent check moved from Euclidean to Chebyshev) and
  de-duplicates combined-flag results.
- **A dodge goes on its key, never armed** (2026-12-18, PLAN-pathfinding-and-click-to-move.md Decision 12, replacing
  arm-then-confirm): the press steps the footprint one tile toward the held WASD keys (combined: W and D is a diagonal;
  opposite keys cancel), else toward the tile under the pointer (`ActionTargetingController.TryDodgeAtOnce`, the pointer
  tile recorded whatever is armed). With no key held and the pointer over a window, not the map -- the Dodge slot
  clicked, or its Actions window double-click -- it dodges where the player stands, as it does held in place. The pointer
  over the player's own footprint, or a dodge with no way open, dodges in place and says "Can't dodge that way" at the
  cursor (`ActivationRefusalCursorText`). The keys it
  stepped along are claimed that frame (`ClaimKeysOfThisFramesDodge`, `MapWindow._claimedKeysThisFrame`) so a fresh
  press of one isn't also a move that replaces it. The Actions window's double-click does the same.
- **A blocked dodge turns one direction to either side, never further** (2026-12-23, PLAN-forgiving-dodge.md): aimed south
  it may go south-east or south-west. The rule is Game's (`Dodges.TryChooseStep`; the player's is
  `PlayerCommands.TryGetDodgeStep` over `CanStepToward`), so an NPC's or a longer dodge uses it too. The side tried first
  is the one the pointer itself lies on, not its tile's centre (`DodgeFootprint.LeansClockwise`), for held keys as for
  the cursor; clockwise when it lies on the line or is off the map. The direction turned from is the nearest of the eight
  in angle to the pointer's tile (`DodgeFootprint.StepDirection`): by side of the footprint, a pointer ten tiles east and
  one south was a south-east dodge, which could then have turned to south. All of it is measured on the grid, so every
  projection turns the same way.
- **A turned dodge keeps off hazardous terrain where it can** (2026-12-23): with both sides open, one that enters no
  hazard goes before the pointer's side. Hazardous is the content's own mark, a floor `PathCost` above neutral
  (`TerrainRegistry.IsHazardous`), so a new or modded terrain counts by declaring one; auras don't. Only tiles the
  footprint newly covers count (`Dodges.EntersHazardousTerrain`), as contacts do. A dodge aimed straight at a hazard
  still goes there, and so does a turned one with no other side open.
- A confirmed bug: double-tapping Dodge's hotkey read as it silently cancelling instead of activating.
  `TryActivateWithAutoTarget` (the double-tap path) filters the reachable set down to *occupied* tiles
  before picking one via `ClosestPointSelector` -- exactly what QuickAttack/PowerAttack/ToxicStrike/
  MagicMissile want (double-tap = auto-attack the nearest enemy), but Dodge's own reachable 3x3 block is
  normally all-empty, so the filter found no candidate, queued nothing, and the caller's own "now that
  it fired, disarm" cleanup then read as a cancel. Fixed by giving `TryActivateWithAutoTarget` the same
  `Tag.Self` special case the single-press re-confirm path (`HandleActionSlotPress`) already has: a
  `Tag.Self` action (Heal, Dodge) always auto-targets the caster's own tile directly, bypassing the
  occupied-tile hunt entirely rather than needing an occupant to exist.
- **A press of an armed slot is a click at the cursor; a double-tap uses it in place** (2026-12-24, replacing the
  2026-10-27 rule that a quick re-press and a slow one were the same, and drank a potion either way). A single re-press
  takes the click's own path (`ActionTargetingController.TryConfirmActivationAtTile`), walk into range included, in both
  modes: a potion splashes or marks as a click there would, a melee swing walks up first. A re-press within the
  double-click time of the press before it (`UiInputController.DoubleClickWindowFrames`, counted in input updates by
  `AdvanceInputFrame`, so it works paused) never walks: a swing swings where the player stands, a potion is drunk, anything
  else lands as far as it reaches toward the cursor, as a Shift-click does. The first press of a pair is never held back,
  so double-tapping a slot that was already armed uses it as a click on the first press. With the cursor off the map there
  is no tile to click, and a single re-press swings, drinks or marks a target near the player.
- Every activation -- key re-press, hotbar-slot click, map click -- and the hover preview go
  through one selection, `ActionTargetingController.TrySelectActivationTarget`, one rule for actions
  and items: an Adjacent/Self shape lands around the caster, whatever the mode; a
  `GameTags.TargetingSelf` action or item double-tapped lands on the player (a potion is drunk),
  while a click or single re-press with one follows the mode; Ground mode (the player's, or a
  GroundOnly activator's) lands on the cursor tile in range -- a potion splashes; Target mode marks the
  target on the cursor tile in range, else (a TargetingSelf map click) the player, else the target in
  range nearest the cursor, or nearest the player with the cursor off the map -- searched only
  `MapViewState.TargetSearchDistanceTiles` (default 2, Manhattan) around that point. That search is fuzzy
  targeting (2026-11-20): equally near tiles go to the one whose target Target mode prefers on a single
  tile -- Blocking, then Tiny, then Phasing (`MarkingPriority`, `TargetResolution.MarkingPriorityAt`, the
  same rule as `PickMarked`) -- and only then to the one nearer the player. Ground mode is exactly the tile
  aimed at, except that a wall stands for the floor beside it (next bullet). Nothing to land on, or a
  refused confirm, leaves it armed with nothing paid. "Off the map" includes over another window: the
  map reads a hovered tile only while `PointerState.IsOver` it (`PointerState.HoveredElement`, the
  element the input handlers were handed that frame), so a hotbar click isn't aimed at the tile under
  the hotbar.
- **In Ground mode a wall stands for the floor beside it** (2026-12-24, PLAN-non-targetable-tiles.md). What can't be aimed
  at is Game's `TargetResolution.IsTargetableTile`: a wall, or off the map. The search distance is
  `MapViewState.TargetSearchDistanceTiles`.
  - **In reach near it:** the use lands on the nearest tile in reach, ties going to the one nearer the player.
  - **Out of reach:** the click walks into range of the nearest floor the player has a clear line to
    (`TargetResolution.NearestTargetableTile`), whatever the action's own aim rule is, so a wall never stands for a room
    behind it.
  - **Neither:** the confirm is refused with "Can't aim there", armed and unpaid.
  - **Not for a drop or a toggle being put down:** those follow the drop rule, on the tile pointed at (walked to when it is
    out of reach: "Item piles and dropping") or nowhere.
- **The player's aim shows only what they know** (same plan, Decision 5), so aiming never gives away a wall or a creature.
  - `GameModuleContext.PlayerAimResolution` is a second `TargetResolution`, which `TargetingView` answers the highlight, the
    hover preview and the choice of tile from. Whatever lands, windup telegraphs, NPCs and the search for a walk into range
    use the real one.
  - **Walls** are `KnownWalls`: a wall blocks once explored, while Earth Sense feels it, or in Admin Mode, which is when the
    map draws it. Its `Version` follows what is known, so a cached highlight or preview does too.
  - **Creatures:** a previewed projectile passes through one the player can't see or sense (`pathsMeetOnlyWhatIsSeen`). The
    shot itself still hits it, so it may stop short of its preview.
  - **An aim an unseen wall stops** is refused when confirmed (`TargetingView.IsStoppedByUnseenWall`): "Can't aim there",
    armed and unpaid. Only the aim is asked: a shape such a wall merely cuts short still lands.
- Ground mode fires on a tile with nothing on it, for every shape and every activator, and pays its
  activation effects as usual (decided 2026-11-02): aiming at a space that holds no target when it is
  aimed is deliberate, and future gameplay depends on it; a miss animation will show it. Only Target
  mode refuses for want of a target.
- `MapWindow` telegraphs every entity's (not just the player's) in-flight `PendingDelayedActionComponent`
  every frame (`ActionTargetingController.AllPendingDelayedActionTargets`, a small `PackedComponentPool`
  -- dense iteration, no spatial index needed): dark green for the player's own; an
  enemy's in the area colours, by `Tag.Dodgeable` ("Aura look"). A charging entity (player included) also
  gets its action's sprite/glyph badged above its footprint (`MapWindow.DrawChargingBadge`) -- item
  windups are out of scope, nothing today has a delayed/charging item activation.
- `TestDummyBlueprint` (`Game/Blueprints/NPCs/Generic/`): a stationary, high-regen (`Constitution` 300) practice
  target spawned a few tiles from the player. Since the NPC behavior plan's Phase 4 it decides like any creature: a race
  of its own (an empty `RaceFacet`, so anything of another race is hostile to it) and one grant, `EngageMelee`, so it
  winds up Power Attack only with a hostile beside it. No `MovementComponent`, so `MovementSystem` never visits it; its
  `NpcDecisionComponent` puts it in `NpcDecisionSystem`'s stripe set. Its own `PowerAttack` override still adds a 3 s
  cooldown after the attack lands. `TestDummyComponent` and `TestDummyAttackSystem` are gone.
- `TestMapBuilder`'s population percentages (`GroundPopulationPercent`/`UnderGroundGhostPercent`/
  `FlyingFairyPercent`) halved again (5/3/3 -> 3/2/2) for the new deliberate, telegraphed combat pace --
  on top of, not instead of, the earlier FPS-driven halving already there.

### Enemy Attack Indicator + follow-up combat/performance work

The charge-fill indicator: TODO.md's own top-priority
"Enemy Attack Indicator" -- a bottom-up per-tile fill (since plan 7.3 a fill layer of the map's tile overlay, `MapOverlayTexels`)
showing a Delayed action's windup progress (0% at charge start -> 100% at activation), layered over
the existing flat telegraph wash from Combat Overhaul: Dodge above. Two further fixes landed
alongside it, found while chasing the framerate regressions that surfaced during that work:

- **`TestCombatBehaviorSystem`'s `IsAttackable`** (`Game/Modules/NpcBehavior/Systems/`) no longer
  allowlists "the player or a Fairy" -- it now compares real `RaceComponent` values, attackable iff
  the candidate carries a race different from the attacker's own (and isn't dead, checked first). A
  raceless candidate (a shop, a container, any non-creature prop) is never attackable -- nothing to
  compare. This also fixes two real bugs the old allowlist had: a dead Fairy's corpse (stays fully
  populated and occupying its tile for future looting, `DeathSystem` never destroys it) used to
  still read as a valid target; and a Fairy adjacent to another Fairy used to attack it too, since
  nothing excluded "an entity of my own race." Both are gone now as a natural consequence of the
  real comparison, not a special case. `_playerQuery`/`IsFairy` became dead code and were removed
  (from `TestCombatBehaviorSystem` and its owning `NpcBehaviorModule`) -- the player is "a different
  race" the ordinary way, by being Human, no special-casing needed.
- **`DelayedActionSystem`** (`Game/Modules/Actions/Systems/`) was the single biggest framerate
  contributor found via the `phase-performance-testing` skill: a live diagnostics capture showed
  `PendingDelayedActionComponent.Count` over 10,000 map-wide during ordinary NPC-vs-NPC combat, and
  this system -- alone -- costing ~79ms of a 1000ms/sec budget, because unlike every sibling
  countdown system (`ActionLockSystem`/`ActionCooldownSystem`/`StatModifierExpirySystem`/
  `BurningSystem`, all `TieredEntityStripeSet`) it used a flat, untiered `StripeCount = 1` -- visiting
  every single pending entity, every single frame, forever. Now tiered off `ProcessingTierComponent`
  via `ProcessingTierWiring.CreateAndWire`, `StripeCountValue = 10` matching `ActionLockSystem`'s own
  (the two need to visit a given entity on the same cadence -- see below). Measured result: 78.95ms/sec
  -> 13.53ms/sec, -82.9%. Deliberately did *not* also adopt the older, independent `ITickCountdown`/
  `CountdownTicker` proposal TODO.md used to carry for this: `DelayedActionSystem` still reads
  `ActionLockComponent.CurrentLockFramesRemaining` directly rather than owning a second, separate
  timer, specifically because two independently-tiered clocks for the same entity could drift out of
  sync (one system's own tiered cadence lagging or leading the other's), delaying -- or worse, racing
  ahead of -- exactly when the lock actually clears. That exact invariant (the lock reaching 0 and the
  action resolving happen in the same tick, always) is what `MapWindow`'s own charge-fill telegraph
  depends on for correctness. Sharing one clock, tiered identically, keeps both the resolution timing
  and the UI's own progress reading consistent, at the cost of the same bounded, self-correcting
  staleness every other tiered consumer here already accepts.
  **Superseded 2026-09-11:** both systems are off tiers entirely.
  `ActionLockSystem` is deleted (the lock is a deadline, `ActionLockComponent.UnlockedAtFrame`), and
  `DelayedActionSystem` is a plain `ISystem` driven by a timer wheel over
  `PendingDelayedActionComponent.ReadyAtFrame` -- a copy of that same lock deadline, taken when the
  action is queued. The drift this paragraph guards against is now impossible by construction rather
  than by keeping two cadences aligned, and the system touches only the windups ending this frame.
- **`TestDummyBlueprint`'s own `ProcessingTierComponent(Local)` grant was in the wrong order.**
  Reported live: the charge-fill indicator drew smoothly for every entity except the TestDummy,
  visibly choppy (catch-up-then-pause) there specifically. Root cause: `Build` merged
  `ActionLockComponent`/`SimpleHealthComponent` *before* `ProcessingTierComponent(Local)` --
  `ActionLockSystem`'s/`SimpleHealthRegenSystem`'s own `TieredEntityStripeSet` each read this
  entity's tier exactly once, the instant their own driving component was merged, and cache it
  permanently (`ProcessingTierSystem` never revisits a `MovementComponent`-less entity to correct
  it later). Both read no `ProcessingTierComponent` yet at that point and defaulted to Beyond --
  the exact misclassification the Local grant exists to prevent, just still happening for those two
  systems specifically, because it landed a few lines too late to matter. Fixed by moving the
  `ProcessingTierComponent(Local)` merge to be the first line in `Build`, before anything else --
  see that blueprint's own doc comment for the full mechanism. Confirms this class of bug is about
  grant *order*, not just grant *presence*, for any future stationary fixture following the same
  pattern.
- **Every indicator completed at ~80-90%, never full -- the fraction source itself, not the
  smoothing.** Reported after the TestDummy fix above: consistent for every entity, not just the
  previously-broken dummy. `DelayedActionSystem` resolves an action and removes
  `PendingDelayedActionComponent` in the exact same tiered visit that finally observes
  `ActionLockComponent.CurrentLockFramesRemaining == 0` -- so that raw value is *never actually
  observable at 0* from `MapWindow`; the last frame an entity is ever seen pending, it's frozen at
  whatever `CurrentLockFramesRemaining` held after the second-to-last decrement (up to
  `ActionLockSystem`'s own `StripeCountValue - 1` frames short of true completion), then the entity
  vanishes. For `PowerAttackAction`'s 60-frame windup (decrementing by 10 each visit), the last
  observable state is `remaining=10`, i.e. `50/60 ≈ 83%` -- matching the reported figure closely.
  Fixed by dropping `CurrentLockFramesRemaining` from the fraction entirely: `MapWindow
  .TrackChargeElapsedFraction` (renamed from `SmoothChargeFraction`) now accumulates real elapsed
  frames since each charge was first observed and divides by `CurrentLockTotalFrames` directly,
  reaching exactly 1 at `totalFrames` elapsed regardless of the stepped countdown's own granularity
  -- safe only because the Local-tier filtering above already excludes anything whose real
  resolution could meaningfully lag its nominal duration, the exact case the old "never exceed the
  raw target" clamp existed to guard against. (Since the timer-wheel rewrite the stepped source
  itself is gone -- the lock is a deadline and nothing decrements it -- so no tier can lag its
  nominal duration any more; the elapsed-time fraction is kept regardless, since it reads no
  component per frame.)
- The elapsed-time fraction was then replaced by `IMapViewQuery.GetChargeFraction`, which reads the
  pending action's `ReadyAtFrame` against the simulation clock. Its per-entity state only reset on a
  Draw that saw the entity not charging, so an NPC queuing its next attack on its resolve frame
  (every time with a 60-frame windup on `TestCombatBehaviorSystem`'s 15-frame stripe) inherited the
  previous charge's full fill and sat at 100% for its whole windup. The simulation-derived fraction
  has no state to carry over, freezes while the simulation is paused, and resumes at the true
  progress for an entity that enters Local tier mid-charge.

### Body parts / Complex health

- **Every race has body parts; what isn't a creature (a chest, a shrine, a shop) has simple health** (2026-12-25,
  `PLAN-complex-health-for-every-race.md`). A race has at least one Vital part or the build refuses it by name: with none,
  nothing could kill it. One with nothing to injure (the test dummy) declares a single part.
- Body parts are the race's `BodyPartTemplate`s, shared, plus a `BodyPartStateComponent` a creature gets the first time
  something happens to it. No marker component: `EntityBodyParts.Has` is what "Complex" means. Simple health is
  `SimpleHealthComponent`, ticked by `SimpleHealthRegenSystem`.
- `HealthQueries.TryGetTotals` is the one chokepoint for current/max HP (Simple first, else sums
  parts). Its maximum has the `MaximumHealth` stat modifiers applied -- to each part, then summed, for
  Complex -- so callers never apply them again; the base is read only as `TryGetBaseMaximum`.
- Regen: Simple ticks its pool; Complex regens the single lowest-%-HP part per due entity.
- Death: Simple at 0 HP. Complex the instant any Vital part hits 0 (Goblin and Fairy: Head, Torso, Internal), independent
  of summed total. So the same total lasts fewer hits as parts than as simple health: a Fairy's 100 took 20 hits of 5 before
  and takes about 13 now. Accepted: totals are a balance pass's to change.
- **A Ghost dies only by its Binding**, the magic that holds it to the physical world: every other part can be destroyed.
  `BodyPartType.Binding` is a type of its own so that nothing aimed at `Internal` finds it. A hybrid keeps it Vital beside the
  other race's vital parts, at its own 10 health.
- **A Fairy's wings keep it at full speed** while either works, whatever happens to its legs (`BodyPartEffectsSystem`).
- Non-vital part at 0 -> `IsDisabled` + 10s regen lockout (not death). `BodyPartEffectsSystem` turns injured and disabled
  limbs into movement and melee penalties.
- **Measured** (headless Release A/B, seed 1, frames 600-3600, 6 runs a side): no cost found and no memory added. Median all systems
  1.488 to 1.344 ms a frame, but runs spread 1.38-1.81 before and 1.23-2.22 after, and the builds played different worlds
  (8,001 corpses against 2,394), so the drop isn't a saving. The health, limb, burning and poison systems together: 0.179 to
  0.170 ms. Pools 246.9 to 246.2 MB: `BodyPartStateComponent` 5.8 to 8.5 MB, `SimpleHealthComponent` 4.0 to 0.6 MB.
  `ItemActivationSystem`'s worst frame rose from 2-4 to 6-8 ms in every run; not traced, and within the frame limit.
- `HealthDamage.Apply`/`HealthHeal.Apply` dispatch Simple/Complex; targeting mode (single part --
  random/most-damaged/a specific type -- or every part at once) is now shared by damage and heal, see
  "Damage/heal modifier & targeting consistency" below.

### One body from two races (2026-12-24)

**Any two races make one body by rule, with no pair written by hand** (`PLAN-merging-body-plans.md`, which also says how other
games do it). Before this the second race's parts were appended to the first's: two heads, four arms, a throw on the first hit.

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
- **`EntityHeritage`** (races, classes, applied part count) is what a view compares to know a name or race line has changed. The
  inspector's race line once kept showing the old race.
- **The Rat** is the first race that isn't upright (four legs, head level with its torso), spawned only from Admin Mode until
  TODO "Janitor Mobs".
- **Measured** (headless Release A/B, seed 1, frames 600-3600, 3 runs a side): all systems 1.293 to 1.311 ms a frame, +1.4%
  against a 1.7% spread, nothing flagged. The two builds played different worlds, as expected: Goblin Fairies are among the
  spawns. `ComplexHealthRegenSystem` (-25%) and `BodyPartEffectsSystem` (-32%) got cheaper for the same number of hurt creatures,
  probably from reading one array where there were two; that wasn't isolated. Memory: `BodyPartStateComponent` +2.5 MB for
  11,577 holders, live heap +5.1 MB, one run a side. Hybrids being hit or gaining a race aren't measured on their own.

### Changing size: hybrids, Grow and Shrink (2026-12-24)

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

### Limb-specific gameplay penalties

`Game/Modules/BodyPartEffects/BodyPartEffectsSystem`:
Leg/Foot condition -> `StatModifierTarget.MovementCooldownFrames` (MovementCooldown); Arm/Hand condition ->
`StatModifierTarget.OutgoingDamage` scoped to `ConditionTag: Tag.Melee` (DirectDamage -- see below).
Each damaged part has its own linear-lerp penalty (1x-2x step time, 1x-0x damage by HP%): Leg/Foot penalties
compound multiplicatively across however many parts the entity has, Arm/Hand ones are averaged, so one destroyed
hand costs its share of melee damage and never all of it. All-parts-disabled -> hard block
(`MovementDisabledComponent`/`MeleeDisabledComponent`) replaces the multiplier. `BodyPartType.Wing`
suppresses the penalty entirely (unused by any race yet). Movement/melee consumption landed;
lifting/pickup gating still open.

### Damage/heal modifier & targeting consistency

Full record: this session. `StatModifierComponent.ConditionTag` (a `Tag?`) generalizes "this modifier
only applies to e.g. melee/healing/potion activations" -- `StatModifierMath.GetEffectiveValue(s)` take
an optional `activeTags` and skip a modifier whose `ConditionTag` isn't in that list. Replaced the old
one-off `StatModifierTarget.MeleeOutgoingDamage` special case entirely (now `OutgoingDamage` +
`ConditionTag: Tag.Melee`); `BodyPartEffectsSystem`'s own grant/find/remove now key off
`(Target, ConditionTag)` together, not `Target` alone, since a player-granted modifier can now share a
target with a body-part-condition-granted one.
- `StatModifierTarget.OutgoingHealing`/`IncomingHealing` mirror `OutgoingDamage`/`IncomingDamage`;
  `HealthHeal.ComputeAmount` is the shared flat+percent-then-modifier-chain calculation both the Simple
  path and every `ComplexHealthHeal` path call.
- `DirectDamage`/`DirectHeal` both take `PercentOfMaxHealth` (of the modifier-effective max health,
  `HealthQueries.TryGetEffectiveMaximum`) alongside their existing flat amount (`MinAmount`/`MaxAmount`
  roll, `FlatAmount`) -- combined into one base amount before any other modifier runs.
- `BodyPartTargetMode` (`SingleTarget`/`LowestPercentage`/`All`) is shared by both effects.
  `SingleTarget` (default for damage) keeps today's random-or-specific-type-with-fallback behavior.
  `LowestPercentage` targets the single most-damaged part (`BodyPartSelection.PickLowestPercentage`,
  previously only reachable by passive regen). `All` (default for heal, preserving every existing
  potion/scroll's "heals everyone" behavior) computes the total **once** against the entity's overall
  effective max, then splits it evenly across however many parts exist -- deliberately not a per-part
  percentage, so a flat amount (or an additive modifier) isn't multiplied by body-part count.
  `ComplexHealthDamage.ApplyToAllParts`/`ComplexHealthHeal.ApplyToAllParts` are the respective
  implementations; damage publishes one aggregate `EntityDamagedEvent`/`EntityDiedEvent` pair for the
  whole hit rather than one per part (`BodyPartDamageEffects.PublishAggregateDamageEvents`).
- **Status effect version** (prevention/effectiveness/duration for Poison/Burning and any timed
  `StatModifierComponent` grant): `StatusEffectImmunityComponent` (`Game/Modules/StatusEffects/`) is
  a hard on/off gate, not a StatModifier scale -- timed (`RemainingDurationFrames`, null =
  permanent, ticked by the new `StatusEffectImmunityExpirySystem`) or permanent, checked by
  `StatusEffectImmunity.IsImmune` at the true chokepoint each effect already funnels every grant
  through (`PoisonEffects.ApplyStack`, `BurningEffects.ApplyStack`,
  `BurningApplier.ApplyBodyPartScopedStack`, `ParalysisEffects.Apply`), each of which now also
  takes optional `EventBus?`/`IPlayerQuery?` params (threaded from each module's own `Configure`-captured
  fields) so a blocked grant publishes `StatusEffectImmunityBlockedEvent` -- player-involved-only,
  mirrors `EntityDamagedEvent`/`EntityHealedEvent` -- logged by `PlayerActivityLog` as a `BLOCKED` line.
  `StatusEffectsModule` is now an `IGameModule` (was
  a plain `IModule`) purely to reach `ProcessingTierEvents` in `Configure` for that expiry system --
  any test building an `EcsContext` via the raw `Engine.Bootstrapper.Build` (not `GameBootstrapper`)
  must now call `.Configure(context)` on it too, same as every other `IGameModule` in that list
  (see `FloorBuilderTests.BuildEcsContext`). `Tag.Poison` (new) and `Tag.Fire` (already existed) are
  now threaded as `damageTags`/`activeTags` into Poison/Burning's own `HealthDamage.Apply`/
  `StatModifierMath.GetEffectiveValue` calls, so a `ConditionTag`-scoped `IncomingDamage` modifier
  reduces one damage type specifically -- no new `StatModifierTarget` needed for that pillar.
  `StatModifierTarget.Outgoing/IncomingBuffDuration` and `Outgoing/IncomingDebuffDuration` (4, split
  by the granted modifier's own `Polarity`) scale a `StatModifierGrant`'s `DurationFrames` and
  `PoisonEffects.ApplyStack`'s own `durationInTicks` (unconditional there -- an aura-refreshed grant
  has no real activator to scope a `ConditionTag` against). Burning has no independent duration to
  scale (a stack's own decay -- one removed per tick -- is its only duration signal, and that same
  `StackCount` also drives its damage) -- deliberately not attempted. Two real, catalog-registered
  test potions (`ImmunityTestPotion`/`ResistanceTestPotion`, granted `quantity: 5` in
  `PlayerKit` like every other starting potion) exercise all three pillars end-to-end.
- `EntityHealedEvent` mirrors `EntityDamagedEvent` (player-involved-only, consumed by
  `PlayerActivityLog`'s new `HEAL` log line) -- published by `HealthHeal.Apply`/`ComplexHealthHeal` when
  both an `EventBus` and `IPlayerQuery` are supplied (both optional, unlike `HealthDamage.Apply`'s
  required `eventBus`, since most low-level heal callers/tests have no need to observe one landing).
- `SimpleHealthRegenSystem`/`ComplexHealthRegenSystem` now route their own periodic tick through
  `HealthHeal.Apply` (`flatAmount`: the live Constitution-derived amount, `sourceEntityId`: the
  entity itself -- a self-heal) instead of mutating health inline, so a regen tick also carries
  `OutgoingHealing`/`IncomingHealing` and logs a `HEAL type=Regeneration` line. `ComplexHealthRegenSystem`
  now takes a `PackedComponentPool<SimpleHealthComponent>` purely to satisfy `HealthHeal.Apply`'s
  Simple-vs-Complex dispatch check (always resolves Complex for the body-parts-only entities it
  drives) -- mirrors `ComplexHealthDamage.Apply`'s identical requirement.

### Corpse looting

- Right-click "Loot" (disabled if not adjacent) opens `InventoryManagementWindow` +
  `SecondaryInventoryWindow` (`Presentation/UI/Looting/`, renamed from `CorpseInventoryWindow` once
  containers landed), both menu-mode windows.
  `SecondaryInventoryWindowController` owns open/close/replace, written generically for chest/shop
  reuse.
- Items drag both directions. Taking from a corpse or container and giving both join equal stacks
  (`InventoryActions.MoveUnits`: "Stack controls").
  `UiInputController` locates the drop target's grid via `Element.Tag`, not `Window.Content` (some
  grids never set Content -- was a real bug source, fixed).
- Non-player inventories capped at 20 distinct stacks (`InventoryCapacity.MaxNonPlayerStackCount`);
  player unlimited.
- No real loot table yet -- Goblins/Fairies/Ghosts get a **temporary** random 0-20-stack inventory
  (`TemporaryNpcLootGrant`).

### Corpse loot rights and mob looting

Landed 2026-10-09 (replaced TODO.md "Corpse looting rights based on damage dealt" and the V1 of "Mobs
looting corpses").

- **Damage ledger** (`Game/Modules/Health/DamageLedger.cs`): `DamageContributionComponent` (Multi pool,
  one per source entity: its `ActionSource`, a float total, first-hit frame) on the victim, plus
  `DamageLedgerExpiryComponent` (Packed, a timer). Recorded at every damage path --
  `HealthDamage.Apply`'s Simple path, `ComplexHealthDamage`, `BodyPartBurningSystem` -- as the health
  actually removed (after IncomingDamage, capped at what the target or the hit part had left;
  `BodyPartDamageEffects.ApplyToPart` returns it). Only entity sources count: terrain, aura, Admin and
  self-damage credit nobody. DoTs credit their applier. `HealthCost` records nothing (a cost isn't damage).
- **Reset**: the whole ledger clears 30 s after the victim last took recorded damage. A hit writes only
  `LastDamagedFrame`; `DamageLedgerExpirySystem`'s wheel re-arms the deadline from it when it fires, so
  the wheel is rescheduled at most once per 30 s per victim, not per hit (aura DoTs hit many entities
  every tick). A hit landing after the quiet period but before the expiry ran clears the stale ledger first.
- **Loot owner**: `DeathSystem` writes the top contributor (ties: earliest first hit) into
  `DeadComponent.LootOwnerEntityKey`, then clears the ledger -- the advanced boss loot box entry reads it
  there, before the clear. `LootRights` (`Game/Modules/Death/`): only the owner for 30 s after
  `DiedAtFrame`, then anyone; open at once with no owner, an unloaded owner or a dead owner; containers
  are never reserved. Rights only widen, so checking when a loot starts is enough.
- **Player**: the map's "Loot" option reads `EntityInteractionView.IsLootReservedFromPlayer` and shows a
  disabled "Loot (reserved)"; Admin Mode ignores it. It is the only way a loot window opens.
- **Merging**: `InventoryActions.MoveUnits` tops up the looter's interchangeable stacks (the
  `StackTemplate` match) before moving any remainder whole, so a non-player looter with no free slot can
  still top up what it carries. `LootEveryStack` (the loot window's Take All) builds on
  it. Every move between inventories uses it, NPC looting included; trade staging uses `MoveTradeOfferUnits`.
- **NPCs** (`NpcLooting`, formerly `NpcCorpseLooting`, a branch of `TestCombatBehaviorSystem` after heal/melee/ranged, before
  wander): loots the first corpse on or around its footprint that is simulated, not yet looted and holds a
  stack or currency, if `LootRights` allows -- marking it looted first, whether or not anything fits.
  Refused everywhere: no corpse for 30 s (`CorpseLootRetryComponent`, a plain deadline). Opportunistic: no
  pathing to corpses.
- **Looted marking**: opening a corpse marks it looted, player or NPC, even with nothing taken. The loot
  bag shows while a corpse or container holds a stack or any currency.
- **Potion-abuse poison** is credited to whoever used the potion (`ItemActivationSystem.PotionTargetRule`),
  not its target: a thrown potion landing on a target still on its potion cooldown is the thrower's damage
  and kill. Crediting the target made every such death read as "killed by itself" (found with a temporary
  Debug self-kill stack trace, since removed).
- **Gotcha, found by the benchmark**: a tile beside an NPC can hold an unbuilt skeleton, so the corpse
  check reads the tier before any other pool (the Debug skeleton access guard threw). A regression test
  needs a real skeleton across a neighborhood boundary -- placing a hand-made one on the map re-tiers and
  builds it.
- **Cost**: headless A/B against the commit before (Debug): `TestCombatBehaviorSystem` +25% (+0.42 ms/frame)
  for the loot scan, Action/DelayedAction systems ~+10% (+0.02 ms each) for recording hits,
  `DamageLedgerExpirySystem` ~0.01 ms. A first loot scan resolving tiles through `TargetShapeResolver`'s
  de-duplicating `Adjacent | Self` union cost +61%; a direct rectangle loop replaced it.
- Industry comparison (OSRS most-damage drops and 60 s private window, WoW first-tag, GW2 participation
  threshold, EverQuest aggregate damage): most-damage resists tag griefing but lets a late high-DPS
  joiner take a fight; no party pooling yet (two goblins split credit); the victim doesn't heal back on
  reset. Melee hits every adjacent tile, allies included, so NPCs often out-damage each other.

### Item piles and dropping

Landed 2026-11-07 to 2026-11-08 (replaced TODO.md "Dropping items on the ground"; plan
`PLAN-dropping-items-on-the-ground.md`, which records each step as built and every decision changed along the way).

- **A pile is an ordinary entity.** `ItemPile` (`Game/Blueprints/Objects/`) is a non-blocking (`NonBlockingKind.None`)
  container with no health and no stack limit (`ItemPileComponent`, `ContainerComponent`, `UnlimitedStackCountComponent`).
  So the loot window, Take/Take All and NPC looting all work on it unchanged. `ItemPileEndings` observes the
  stack and currency pools, and `ItemPileEndingSystem` destroys a pile the frame after it holds nothing. It is never marked
  looted (`LootCommands.MarkLooted` skips it), and the map draws it as a `MapDrawItemKind.FloorObject`: a living non-blocking
  entity that is neither Tiny nor Phasing, lying at its footprint like a corpse with no corpse marker.
- **A pile of one item is that item** (2026-12-25, `PLAN-single-item-piles.md`). While every stack is of one item and there is no
  Gold or Credits, the pile has the item's name, description and picture wherever a name or look shows.
  - **One question, read each time:** `ItemPileContents.TryGetOnlyItem`, never stored, so it can't fall out of step. Units that
    differ (a lit idol, a wand's charges) are still one item. Only a blueprint with `AppearanceFacet.ShowsOnlyItemHeld` is asked,
    so a chest holding one item is still a chest, and an entity's own name or sprite component still wins.
  - **What keeps a name on screen compares the item** (`EntityNaming.TryGetOnlyItemShown`): Inspection and an open loot window
    follow the contents.
  - **Size and place:** `MapEntityLayout` fits an item (`EntityVisualView.IsItem`) into `GroundItemTiles` (0.4) of a tile by its
    longer side, whatever its sprite's placement, in the tile's front corner, where it shows below the feet of whoever stands on
    it. The renderer and the pointer picker both ask it. With no sprite it is the glyph in the small map font.
  - **Any other pile is a small bag,** centred, 0.55 of a tile wide by its sprite's own `PixelsPerTile`.
  - **No loot bag badge on any pile,** which would be as big as the item, and no count: the Left Alt labels give both.
  - **Credit:** `ActionSource.FromEntity` takes the build's one `EntityNaming` (`GameModuleContext.EntityNaming`), so a lit idol
    lying alone is credited by name. Credit is fixed when the aura is placed: a second item later doesn't change it, and an idol
    dropped into a pile of other things is credited as "Item Pile".
- **One drop rule, `ItemDrops`, for every way to drop.** It covers a menu Drop, a drag, onto the ground or into a container:
  - A corpse or a container on the tile takes the drop, on any of its footprint tiles, as long as its footprint touches the
    dropper's. Preference goes corpse, then container, then pile. A reserved corpse (`LootRights`) and a container with no
    room refuse.
  - A standing shop refuses (`IntoShop`).
  - Any other tile within `ItemDrops.Targeting` (the dropper's own tile and the 8 around it, never a wall) gets a new pile.
  - What moves is the drop's own amount (`ItemDrop`) of a stack, of each of several, or of a currency ("Stack controls").
  - Each unit keeps its `Override` and lit state, so `ToggleItemHolderSync` moves a lit toggle with it, and a pile radiates.
  - Refusals are `ItemDropRefusal` (`ItemDropRefusals` holds the per-entity ones that `ActionStateView.GetDropRefusal`
    shares), not `ActivationBlocker`: a drop isn't an activation.
- **At once, no action lock** (but see "Falling from the air" for a drop while flying). `ItemDropCommands` (in `GameCommands`) drops for the player immediately, even with the
  simulation paused behind an open inventory. A first version queued drops as Immediate actions through `PlayerCommands`;
  in game, a drag from the open (pausing) inventory then landed only once it closed, and the lock made inventory management
  tedious.
- **Presentation: one placer, `PlayerItemDrops` (`IPlayerItemDrops`).** It is carried on `InventoryServices`, and given to
  `MapDropHandler` and `DragDropArming`.
  - Menus: Drop on the player's own grid cells, currency row and hotbar item slots, each opening the amounts. They
    are disabled while refused or while a shop is open.
  - The menu arms `MapViewState.ArmedDrop`. `ActionTargetingController` aims it through a private `DropTargeting`
    activator; a Game activator would need a content codec.
  - A confirm places it on the exact tile through `IItemDropPlacement` (`ItemDropPlacement` over `ItemDropCommands`, a
    constructor dependency of `ActionTargetingController`), whose `RefusalAt` says why a tile won't take it now.
  - **Out of reach, it walks there and then drops** (2026-12-24), as an attack out of range does: a menu Drop's click or single
    re-press, a drag released on the map (`IPlayerItemDrops.PutDown`, armed or not), and a toggle item or toggle action being
    put down. One question decides it, `ActionTargetingController.TryGetWalkToPutDown`: only `OutOfReach` stops the drop, and
    the tile isn't a wall the player knows. The refusal cursor, the container wash and the lit tile (`HoveredWalkAimTile`) all
    ask it. The walk ends where the aimed tile is within `ItemDrops.Targeting`, for a container too, and carries the drop
    (`ArmedActivation.Drop`), disarming it. On arrival it goes through `TryDropAt`, and a refusal that only shows from close by
    (loot reserved, no room, a wall seen on the way) is said at the cursor. Never with Shift or a double-tap, and never while
    paused, where a drop in reach still lands. A standing shop is refused from any distance.
  - An armed drop carries the drag ghost (`DragGhostContent`, at hotbar-slot size), and `ArmedDropHover` gives it a drag's
    green/red container wash and "Add". A menu option behaves exactly like its matching gesture.
  - A drag of the player's own goods held over the map for `ItemDetailsWindowController.PointerAwayGraceFrames` arms its
    drop (`DragDropArming`), which closes the inventory while the drag goes on. The drop is disarmed when the drag ends.
  - Cursor text is `DropCursorText`: "Drop", "Add", "Bind" over a hotbar slot, "Unbind" off one. It hides only what it
    showed. A drag off a hotbar slot only unbinds: it names no inventory as its origin, so nothing
    moves its item, over a window or a container on the map alike.
- **Kept through unloading.** `NeighborhoodStreamer` publishes `NeighborhoodUnloadingEvent` as an unload job starts,
  `NeighborhoodUnloadedEvent` once its stores drop, and `NeighborhoodPopulatedEvent` after a load's population. Between the
  first two, `ItemPileKeeping` keeps each pile the unload destroys (on `EntityDestroying`) in
  `NeighborhoodRecord.KeptItemPiles` (`ItemPileSnapshot`: position, the stack components themselves, currency) and puts it
  back on load. Keeping a pile as it is destroyed, not all of them as the job starts, matters because an unload is spread
  over frames: a pile taken from or added to meanwhile (a Regenerate under the player) would otherwise come back duplicated
  or lose what was added. A pile holding nothing is not kept. A pile now on a blocked tile moves up to `RelocationRadius`
  (3) to an open one, or is lost. Regeneration keeps piles.
- **Which occupant receives.** `DropReceivers` is the one rule (among the occupants the dropper can see, `IEntitySight`:
  a standing shop anywhere refuses, else a corpse, else a container, else a pile): `ItemDrops` drops through it and
  `IMapViewQuery.FindDropReceiverAt(tile)` hands its decision to Presentation's container wash and "Add", so what is lit
  is what is dropped into. Presentation never chooses the occupants it is asked about.
- **NPCs** (`NpcLooting`): a pile is a candidate with no loot rights and no looted mark. One it can take nothing from is
  passed over rather than counted as its decision, and waiting to retry reserved corpses never holds it off a pile.
- **Found along the way:** nothing repoints a hotkey slot when its stack leaves the inventory, by Give or by drop
  (`RepointAfterUnitMoved` runs only on activation and toggle paths). The slot keeps naming the stack, and works again if
  that stack comes back.

### Storage containers and Currency

- `TreasureChest` (`Game/Blueprints/Objects/`): a `Wall`/`Lava`-style stationary prop (no creature
  identity) marked `ContainerComponent` (`Game/Modules/Containers/`) -- lootable via the map's "Open"
  context menu option even while alive, unlike a corpse (`MapWindow.AddEntityGroup` now gates on
  `_deadPool` OR `_containerPool`). 100 starting health, immune to Poison/Paralysis
  (`StatusEffectImmunityComponent`, permanent) but not Burning. Starts with 1-10 random items
  (stacks of 1-5, `CoreItemsModule`'s definitions) and 0-5 Gold. Uses the existing global
  `InventoryCapacity.MaxNonPlayerStackCount` (20), not a bespoke per-container cap.
- `ContainerDestructionSystem` reacts to the same `EntityDiedEvent` `DeathSystem` does (both
  subscribe independently, no ordering dependency): clears the container's inventory stacks and
  overwrites its `DisplayTextComponent` to "Destroyed" -- a creature's corpse keeps its name/items
  intact, a destroyed container does not. See TODO.md's Destroyed items entry for the eventual
  "mark destroyed instead of delete" follow-up.
- **An opened chest is drawn open** (2026-12-23). Open means opened at least once (`LootedComponent`), whether or not
  anything was taken; it never closes again.
  - The open picture is the blueprint's, `AppearanceFacet.OpenedSpriteId` beside its `SpriteId`: a later facet that sets
    another sprite and no opened one leaves none. `MapViewQuery.TryGetVisual` chooses between them, so everything that draws
    or picks the chest agrees.
  - A standing container drawn open shows no loot bag, even with something left in it. A closed one keeps the plain bag. The grey bag
    remains for corpses, for an opened container with no open picture, and for a destroyed one that still holds currency.
  - `OpenedContainerKeeping` (the Containers module) keeps each opened container a neighborhood's unload destroys in
    `NeighborhoodRecord.KeptOpenedContainers`, as `ItemPileKeeping` does piles, contents and currency included: a chest that
    came back open but refilled would make the picture a lie. On load it is matched by tile and blueprint to the chest the
    population brought back; one the population doesn't bring back (spawned from Admin Mode) isn't made again, and a
    destroyed one isn't kept. An unopened chest comes back fresh, as before.
- `CorpseLootedComponent`/`CorpseInventoryWindow` renamed to `LootedComponent`/
  `SecondaryInventoryWindow` -- both now apply to containers (and, later, shops), not just corpses.
  `SecondaryInventoryWindowController` (unrenamed, already generically named) is unaffected.
- `Game/Modules/Currency/`: `CurrencyComponent` (`Gold`/`Credits` ints, packed pool, overwrite merge).
  Player grants 1-10 starting Gold only (`StartingCurrencyGrant.GrantRandomStartingGold`);
  Goblin/Fairy grant 1-10 Gold + 0-1 Credits (`GrantRandomStartingGoldAndCredits` -- one `Merge`
  call for both fields together, never two sequential grants, since the overwrite merge policy
  would let the second silently zero what the first just set); `TreasureChest` grants 0-5 Gold +
  0-1 Credits inline. `ToString()` follows `DeadComponent`/`ManaComponent`'s own "Label : Value"
  per-line convention for the admin inspection dump.
- Live-testing find: `TextWindow.Build` reset `OriginalText`/`TextColor`/`Bold` on every pooled
  reuse but never `ContentFont` -- a size set by one consumer (e.g. `HealthWindow`'s bigger buff
  font) leaked into whatever next reused that pooled `TextWindow` (confirmed via
  `InspectionWindowContent`'s admin dump rows rendering at a stale size). Fixed at the same
  pool-reset choke point, not per call site.

### Loot currency

Builds directly on the Currency/container work above.

- `CurrencyActions` (`Game/Modules/Currency/`): `MoveCurrency` moves a
  `TransferAmount` of one currency ("Stack controls") and `TryTransferAll` every one whole, reading then writing
  the whole `CurrencyComponent` on each side (never a partial-field `Merge`, since the overwrite
  merge policy would zero the untouched field). No capacity concept -- `InventoryCapacity` is
  purely about distinct stack count, meaningless for a single packed value. `CurrencyType`
  (`Gold`/`Credits`) is a real enum, not an `isGold` bool -- a bool hard-limits to exactly two
  currencies; `TryTransferAll` iterates `Enum.GetValues<CurrencyType>()` rather than naming
  Gold/Credits individually, so a future third currency needs only a new enum case.
- The old static `CurrencyRow` (one read-only `TextWindow` per window) is gone, replaced by
  `CurrencyElement` (`Presentation/UI/Content/`, one per currency -- sprite + "{Label} : {n}" text,
  hover/drag/right-click, mirrors `InventoryItemStackCell`'s shape) and `CurrencyRowContent` (owns
  both elements, hover polling, the context menu: "Stack controls"). Icon sits
  `IconGap` (4px) past the text's own measured width, not pinned to the row's far edge.
- `IInventoryDropTarget` (`Presentation/UI/Content/`, `{ int EntityId { get; } }`) -- implemented
  by both `InventoryGridContent` and `CurrencyRowContent`, so `UiInputController`'s drop-target walk
  (renamed `FindHostingGrid` -> `FindDropTargetEntityId`) finds either one via the same `Window {
  Tag: IInventoryDropTarget }` match: an item dropped on a currency row, and a currency element
  dropped on a grid, both transfer correctly now ("for consistency," per the original ask).
  Currency drags never bind to a hotbar slot (blocked cursor over hotbar slots).
- `DragGhostContent`/`DragGhostState` gained a `CurrencyType` field, drawing the Gold/Credits
  sprite while dragging. Live-testing find: the drag ghost initially used
  `CurrencyElement.CurrentSize` (the whole "Gold : 10 [sprite]" bounds, much wider than tall) as
  its source size, stretching the sprite horizontally -- fixed by adding
  `CurrencyElement.IconSize` (just the square icon) and reading that instead.

### Shops

Builds on the Currency/container and loot currency work above.

- `ItemDefinition.Value` (Gold worth) + `Game/Modules/Shops/` (`ShopComponent`, `ShopActions.
  TryBuyFromShop`/`TrySellToShop`, check-then-commit). `Shop`/`PotionShop`/`GeneralShop`
  (`Game/Blueprints/Objects/`) composed via `CompositeBlueprint`, not inheritance -- same
  shell+stock-part shape `GoblinEngineerPart` established for race+class.
  `ShopWindow`/`ShopWindowController` (`Presentation/UI/Shops/`) mirror `SecondaryInventoryWindow`/
  `SecondaryInventoryWindowController` as a template, not a shared base -- a shop's summary/close
  behavior differs enough (no `LootedComponent`, drives `MapViewState.OpenShopEntityId` instead)
  that extending would have cost more than a focused sibling.
- Player can Give Gold to a shop, never Take it back (`CurrencyRowContent`/`UiInputController` both
  gate on `ShopComponent`). `InventoryGridContent.CellSize` bumped 24->36; a new `ShopItemStackCell`
  (`InventoryItemStackCell` un-sealed for this) swaps in while a shop is open, reusing
  `CellCompareState`'s existing grey-out/green-glow language for trade eligibility (tag + Gold)
  instead of Item Details Comparison.
- A completed purchase merges: `ShopActions.TryBuyFromShop` and a completed trade's shop column run
  `InventoryActions.MergeIntoEquivalentStack` on what the player receives, topping up an equivalent
  stack (same item, Override and cooldown, up to the player's cap) instead of
  leaving a second one. The stack merged into keeps its `StackInstanceId` (hotkeys stay
  bound) and `AcquiredSequence` (so topping up doesn't read as "New"). Staging into or out of the
  trade window never merges -- a staged stack needs its own id to move back.

### Toggles: items and actions (aura stage 2, 2026-10-03)

`PLAN-aura-stage-2.md` (superseding `PLAN-toggle-items.md`), built in five phases, each checked in game.
The rules themselves are in CLAUDE.md ("Toggles and windups"); this is what was decided and found.

Decisions (confirmed in the plan's review, not to be reopened):
- A toggle is a field on the shared definition (`ToggleSpec`), not an activator kind. An item still gets
  `ToggleItemActivator`, because an item's activator says how units are spent: never, lit state per unit.
- Toggles stack and are independent. Each lit unit is its own toggle; an entity may hold several
  sources of one aura, one per toggle, keyed.
- Everything a toggle does is an `Effect` list: held, activation, periodic. Effects are asked first
  (`CanApply`) and are all or nothing, which is also what lets an unaffordable turn-on show disabled.
- Turning on needs only the activation effects; periodic effects that can't apply switch the toggle off.
- Death: a toggle action goes off; a lit item with periodic effects goes off; one without keeps working
  on the corpse. Any holder can hold a lit item.
- An item toggle activates like an action, by its timing, through the pending path (reverses the old
  plan's "direct call, never gated by the lock"). Delayed toggles share the action windup: one
  component for actions and items.
- Toxic Idol is a Delayed toggle item; Toxic Aura a FreeCast toggle action draining 1 mana a second.
  Potions, scrolls and wands stay Immediate. Stances wait on a reversible `StatModifierGrant`.

Choices made while building (reported at each phase):
- `Toggles.TurnOff` takes the definition from its caller; the owner registry (`IToggleOwner`) arrived
  with `ToggleUpkeepSystem`, which is what needs it.
- A holder off the map is not ticked. The trade-offer entities count as simulated, and without this a
  staged lit item with upkeep would be asked to pay and go out.
- A lit item with upkeep that arrives at a dead holder is due at once and goes out on the next upkeep
  update, not inside the stack event: flipping a stack from inside its own change event risked a
  transfer or merge in progress.
- No item cooldowns exist (cooldowns are keyed by action id), so "the cooldown starts both ways" is
  built for actions only.
- No UI binds an action to a slot, so `PlayerKit` binds Toxic Aura to Slot 7 (marked TEMPORARY) rather
  than leaving it unbound. Slot 6 and 7 are locked expansion slots until a Hotkey Expansion Potion.
- `MultiComponentPool.ComponentRemoving` and `EntityManager.IsDestroying` were added for the item
  reconcile: a removal the holder's destruction causes is ignored, so nothing is re-added to a
  recycled id.

Found in game, not by review:
- **Several hotbar slots bound to one stack.** A bought idol merges into the one already held, so two
  slots named one stack of two; lighting a unit moved "the first binding on the stack", not the slot
  pressed, and one slot cycled on, both on, one off, both off. The pressed slot now travels with the
  activation (`ActivatedFromSlot`, through `PlayerCommands`, the request and the windup), and
  `ItemHotkeyBindingActions.RepointAfterUnitMoved` moves only that slot, plus any slot left on a stack
  that is gone. Wands had the same latent fault and use the same rule.
- **A 1-2 s freeze the first time Toxic Aura was used.** Its aura definition had Scroll of Torch's
  Guid. A definition is re-registered whenever its source radiates, so the first use replaced Torch's
  definition, and a definition change rescans every aura source in the world (~370 ms headless; the
  second use, the idol and a first attack were normal). It would also have swapped back on the next
  Torch cast. Found by timing the frame in a full-size headless world, then per system, then inside
  the flip. Fixed with Toxic Aura's own Guid; `AuraContentRegistration` now fails a build with two
  different aura definitions sharing a Guid.

The windup rename (`PendingDelayedActionComponent` -> `PendingWindupComponent`, and the identifiers
built on it) changes the pool's name in diagnostics output, so a benchmark baseline saved before it
lists that pool under the old name.

### Aura stage 3: power and size, targeting modes, anchors, attribution, modifier checks (2026-10-06)

`PLAN-aura-stage-3.md`, built in seven phases, each checked in game. The rules are in CLAUDE.md
("Auras and terrain contact", "Targeting"); this is what was decided, found and measured.

Decisions (confirmed in the plan's reviews, not to be reopened):
- **Totals are dense chunks**, 32x32 `int`, per aura per neighborhood, allocated on first write and
  freed at zero. `int`, not `ushort`: overlapping `ushort` powers pass 65535, and a total wrapping to
  exactly 0 would read as empty and free a chunk still in reach.
- **A source is a power (`ushort`) and a size (`byte`)**; `AuraSourceComponent` stays 8 bytes. Halving
  per tile is gone. Falloff is per aura: `Linear`, `power * (size + 1 - distance) / (size + 1)` rounded
  up, so the edge fades to about 1, or `None`, full power to the edge. Content kept its numbers as
  power and size, so the middle of each aura got stronger (the shrine heals 16, 13, 10, 7, 4).
- **Targeting modes, Ground (default since 2026-10-31) and Target**, the player's choice (T), kept in
  Presentation for the session. Game resolves targets: a request carries a `TargetSelection`, and one
  function (`TargetResolution.Resolve`) turns it into tiles for the activation, the preview, the
  telegraph and NPCs, so what is drawn is what lands. Which activations have a mode and what Target
  affects are the targeting spec's (`Modes`, `TargetModeAffects`); melee, Adjacent shapes and Dodge
  are Ground only.
- **An effect entry says where it lands** (`IEffectEntry.Placement`: `OnEachTarget`,
  `OncePerActivation`, `AtLocation`), so Torch's "attachment mode" is the targeting mode: Target lights
  the entity, Ground anchors the light on the tile.
- **Anchors are ordinary entities** (`AuraAnchor`), ended with their last source, their placer's
  destruction or their neighborhood's unloading; a toggle holding one switches off with it. A maximum
  distance from the caster is a TODO.
- **Attribution is credit only**, to the strongest single contributor at the cell: an entity source's
  entity (an anchor's placer), else the terrain's share, else the aura when several terrain types
  radiate it. The effect still has no source entity. Kill credit follows it.
- **An anchor reaches its placer.** Only sources an entity carries leave it alone; an aura that
  shouldn't hit its placer grants an immunity first -- what makes droppable healing auras and
  explosives work. Toxic Aura holds a Toxic immunity on its user while on.
- **Modifiers are read live, at application**, not snapshotted at the start of a windup. CPU is the
  same either way (one chain walk per amount); snapshotting would add bytes or an allocation to every
  windup -- NPC combat has over 10,000 in flight -- and a capture step beside every entry's apply.
  Incoming modifiers are the target's, unknown until resolution in Target mode, so they are live
  regardless.

Choices made while building:
- `NeighborhoodBits` and `AuraTotals` keep freed bitmaps, chunks and neighborhoods for reuse: freeing
  and reallocating a 131 KB-per-layer bitmap on every step across a seam cost 54 MB over the test walk.
  Found by the zero-allocation test.
- The field used to fix an aura's falloff while it held any source of it, so a definition replaced
  mid-session couldn't strand totals. Since 2026-11-05 no definition changes during a session (a Guid's
  first registration stands; see the data-driven plan's Phase 4 note), so the field reads the falloff
  from the catalog, and the terrain redefinition handlers (`TerrainRegistry.DefinitionChanged`,
  `TerrainCells`) are gone too.
- A Ground windup is resolved from its aimed tile when it ends, like a Target one: the same tiles unless
  the caster moved. A Target selection with nothing on the tile marks nothing and resolves as Ground.
- An emptied anchor is destroyed by `AuraAnchorEndingSystem` the next frame: removals happen inside
  other systems' timer callbacks. Anchors are `NonBlockingKind.None`, so Target never marks one.
- A toggle action switched on in Ground mode anchors what it places on the holder's tile; toggle items
  always place on the holder.
- `AuraSourceIndex` (entity sources by 32x32 chunk, attribution fixed at first placement) lives in
  `AuraField`; an entity source wins a tie with the terrain share; ties between entities go to the
  lowest key. `StatusEffectImmunityGrant` became reversible under a toggle's key: a held immunity is its
  own instance (`StatusEffectImmunityEffects.GrantHeld`/`RevokeHeld`).
- `EffectModifiers.Scale` runs Outgoing on the source entity when there is one and Incoming on the target
  when there is one; damage's Incoming stays at `HealthDamage` and healing's both passes at
  `HealthHeal`, the chokepoints DoTs and regeneration share. Twelve targets were appended to
  `StatModifierTarget` (mana restore and drain, status stacks, proc chance, aura power and size,
  Outgoing and Incoming), so existing values kept their numbers. `IEffectEntry.AmountModifiers` declares
  each entry's pairs.
- **A spell's mana cost goes through the ManaDrain modifiers**: the caster drains itself, so Outgoing
  and Incoming both apply. Before, a spell's cost bypassed every modifier, which the Thrift check found.
  The cost has since become a `ManaDrain` activation effect (see "Costs are activation effects").
- TEMPORARY test content: Fireball (Slot8), the Lantern toggle (Slot9, 4 expansion potions), the Fairy
  Magic Missile override (Delayed, range 8, mode rolled per cast) and 15 mana, the "Radiant" trait,
  30 starting mana, and the four `ModifierTestPotions`.

Measured (Release, headless, seed 1, frames 600-3600, A/B against the commit before the stage; each
phase's run is a different world, since content changed):

| Phase | `EcsContext.Update` ms/frame | Notes |
|---|---|---|
| 1 storage | +7.3% (A's spread 4.3%) | heap 1,225.6 -> 847.6 MB; totals 26,297 chunks, 103.8 MB |
| 2 power/size | 1.764 -> 1.687 (-4.4%) | `AuraSystem` -11.4% |
| 3 targeting | 1.726 -> 1.610 | all within the run's 22% spread |
| 4 placement | 1.790 -> 1.662 | `AuraAnchorEndingSystem` 0.0002 ms |
| 5 attribution | 1.619 -> 1.617 | attribution about 0.04 ms/frame in `AuraSystem` |
| 6 modifiers | 1.555 -> 1.549 | no system flagged |

Storage variants measured in phase 1: 16x16 `int` 91.5 MB, 32x32 `ushort` 52.4 MB, 16x16 `ushort`
47.8 MB, all within noise on frame cost and 11-13 ns a cell. 32x32 `int` was chosen for the `int`
reason above, and because a 16x16 neighborhood's slot array is 96 KB, on the large object heap.

### Costs are activation effects (2026-10-06)

Came out of a review of `EffectModifiers`: a spell's mana cost and a toggle's activation `ManaDrain`
were checked separately against the same mana, so a toggle spell costing 10 with a 10-mana activation
effect passed with 15 and was charged 20. Built in five phases, each checked in game. The rules are in
CLAUDE.md ("Effects", "Toggles and windups"); this is what was decided and found.

Decisions (confirmed, not to be reopened):
- **A cost and an activation effect are the same thing.** `SpellActivator.ManaCost`, `ActionGrant.ManaCost`,
  `ActivationQueries.ManaCostOf` and the separate spell-mana spend are gone; a spell declares a
  `ManaDrain` in `ActivatableDefinition.ActivationEffects`, which every action and item has, not only
  toggles.
- **The name stays `ActivationEffects`, not `Costs`**: it leaves room for effects on the user that aren't
  costs, such as stunning the caster in place.
- **Every refusal has its own text** -- no generic "can't be used" bucket. `ActivationEffectsRefused` is
  gone; each `EffectRefusal` maps to its own `ActivationBlocker`.
- **The hotbar badge shows every cost**, one number per resource in its colour (mana sky blue, health
  red), bottom-left on action and item slots alike. Revisit only if costs outgrow a badge and a tooltip.
- **Health and mana are never rounded** -- damage, healing, mana drained and restored, costs or not.
  Rounding to the nearest made a halved 1-mana upkeep free (0.5 rounds to 0); rounding up would have made
  a -50% modifier do nothing on it. Both pools were already floats, so exact amounts cost nothing.
- **A health cost (`HealthDrain`) is refused rather than killing its payer, split evenly across a body
  plan's parts, and never reduced by damage reduction.** It has its own modifier pair
  (`Outgoing`/`IncomingHealthDrain`). A cost isn't a hit: no damage event, no floating text, no
  inflicted-damage achievement credit.

Choices made while building:
- `ActivationEffects` is an `init` property on `ActivatableDefinition`, not a positional parameter: a
  list has no constant default, and a required parameter would have touched every definition.
- `EffectSequence.CanApply` asks a whole list against one `EffectReservations`, so costs in one list are
  checked together, and returns the first refusal's reason instead of a bool.
- The action-lock check moved to one place in `ActionActivationSystem`, before anything is taken: a use
  waiting on the lock takes nothing. A spell's mana is now taken before its effects land, not after;
  no outcome changes.
- Whether a grant gives an entity a mana pool is read from the definition it will use
  (`ManaUse.DrainsUsersMana`: an activation effect or a toggle's upkeep). `EntityBuilder`,
  `EntityFactory` and `BlueprintContext` gained the action catalog, as they had the aura catalog, and
  `PlayerKit`'s `manaCost: 1` stand-in for Toxic Aura's upkeep went.
- `ManaDrain` and `HealthDrain` implement `IResourceDrain`, so the badge totals (`ActivationCosts`) and
  the mana-pool rule find costs without listing entry types.
- A toggle that is on shows no cost on its slot: turning it off takes nothing.
- NPCs check activation effects too (`TestCombatBehaviorSystem` takes `EffectServices`).
- Entries placed once per activation follow the marked entity: one that dodged or isn't simulated gets
  none of them, and only `AtLocation` entries are placed. Found in the same review.

Found in game, not by review:
- **A halved Toxic Aura upkeep drained nothing.** 1 mana x 0.5 rounded to 0 every second. This is what
  turned "round to the nearest" into "never round" for every health and mana amount.

Found while building:
- Damage was cut to a whole number at five points, and a whole-body hit lost up to (parts - 1) points
  to integer division before being spread across the parts. Both went with the no-rounding rule.

### NPC decisions (Engine.Decisions, Game.Modules.NpcBehavior)

The temporary chain (`TestCombatBehaviorSystem`) is replaced by composed behaviors: what a creature does is its
blueprint's `Behaviors` grants, chosen by the engine's dual-utility arbiter in `NpcDecisionSystem`. Design, decisions and
measurements: `PLAN-npc-behavior-composition.md`.

### Stats / AbilityScores infra

`Game/Modules/AbilityScores/`: `AbilityScoreComponent` (1-300, precomputed `Total`) for 5 Core
(Str/Int/Con/Dex/Cha) + 2 Hidden (Luck/Wisdom, never shown/level-up). Grant modifiers via
`AbilityScoreEffects.GrantModifier`, not raw `StatModifierEffects.Apply` -- keeps `Total` in sync
(precomputed eagerly, unlike other stats). Player rolls 2-10 (cluster 3-7); every other race flat 5
(placeholder). Consumer wiring still open (see TODO.md).

### Dexterity action lock (2026-10-08)

An entity's standard action lock -- every action and item that doesn't state its own duration --
comes from Dexterity, replacing the per-race frame counts (Goblin 54, Fairy/Ghost 48, Human 30).
- `StandardActionLockFrames` (`Game/Modules/AbilityScores/`): linear, 30 frames at Dex total 1 down to
  15 at 300, so maximum Dex acts twice as often. Then `StatModifierTarget.ActionLockFrames` on top,
  rounded to the nearest frame (truncating would drop every Dex above 1 straight to 29), floored at 1.
  No Dexterity score reads as Dex 1.
- Derived on read, never stored: `ActionLockComponent` has no standard length any more. The Dex
  total and the lock modifiers change in many places (grants, base-value changes, expiry, build
  order); a cached value would need a sync hook at each. The read happens only when an entity locks.
- `ActionLockGate.Lock` takes a required frame count, so Core stays free of ability scores; callers
  pass `ActionTiming.ActionLockFrames ?? StandardActionLockFrames.ResolveForEntity(...)` (a
  `LockFramesFor` helper in `ActionActivationSystem` and `ItemActivationSystem`). `Windups.Begin` the
  same.
- `ActionLockFrames` modifiers scale the standard lock alone; an explicit `ActionTiming.ActionLockFrames`, Paralysis and
  the spawn stagger ignore them. A step has its own length ("Movement on its own cooldown"), which they never touch.
- Speed outside the Dex curve is an `ActionLockFrames` modifier, not a Dex bonus: a Dex bonus would
  change size as more Dex-scaled effects are added (Dodge already is one). Engineer and Goblin
  Engineer each grant a permanent -10%. Multiplicative modifiers add rather than compound, so the two
  together are -20%, not x0.81. A slower-than-Dex-1 race takes a positive one.
- Races keep their score grants and get no lock modifier: every creature runs at about 30 frames
  until race score ranges land (TODO "Stats -- consumers"). Goblins became nearly twice as fast;
  accepted.
- Benchmark (headless A/B, 2026-10-08, noisy session): no change beyond run-to-run spread.
  `MovementSystem` read +9.5% inside A's 45% spread, with goblins making far more moves (different
  world fingerprint).

### Status effect stack representation: StatusEffectStack pool deleted

Full record: this session. Resolved the TODO.md "Burning/Poison stack representation" item:
`MultiComponentPool<StatusEffectStack>`/`BodyPartStatusEffectStack` (N chain-linked pool entries
added 1:1 per `ApplyStack`, existing only so `StatusEffectQueries` could ask "what effects are
active, how many stacks" across effect types) are gone entirely -- the magnitude already lived
exactly once, as `StackCount` on each effect's own timer component. `IStatusEffectDisplay` gained
`GetStackCount(ComponentManager, int)`; `TimerBasedStatusEffectDisplay<T>`'s generic constraint
tightened to `where T : struct, IStatusEffectStackCount` (mirrors `TimerBasedStatusEffectApplier<T>`) so it
implements `GetStackCount` generically off the same timer pool it already reads for duration.
`StatusEffectQueries.HasStack/CountStacks/GetActiveEffectTypes` now take
`(StatusEffectDisplayRegistry, ComponentManager, int entityId, ...)` instead of the old pool --
same 3 method names/call sites in `HealthWindow`/`PlayerStatusEffectsContent`, both of which already
had a `StatusEffectDisplayRegistry` on hand (no new plumbing). `BurningTimerComponent`/
`BodyPartBurningTimerComponent` each gained their own `Source` field (mirroring
`PoisonTimerComponent`'s, which already had one) so `BurningSystem`/`BodyPartBurningSystem` no
longer need to walk a separate pool to attribute tick damage -- set once on the 0-to-1 transition,
never overwritten by a later top-off, matching Poison's existing "first applier wins" rule (a
minor, deliberate behavior change from the old arbitrary chain-order pick across multiple
simultaneous sources). `StatModifiers`/`StatusEffectAura`/`StatusEffectImmunity` were reviewed and
found unaffected -- `StatModifierComponent` never referenced `StatusEffectStack`, and
`IStatusEffectApplier`/`StatusEffectApplierRegistry` already read each timer's own
`StackCount` directly (never the deleted pool); reusing that registry for querying was considered
and rejected since `BurningApplier.GetCurrentStackCount` is deliberately scoped to whichever
single mode (entity- vs body-part-burning) is currently hazard-relevant, which would have changed
`HealthWindow`'s "Status Effects" list to flicker based on hazard exposure.

### World scaling: the 3x3 neighborhood window

Landed 2026-09-15 to 2026-09-16 in seven phases, each checked in-game. Replaced a fixed 4000x4000 map
that measured 29.6 GB, 47.7 s startup and 12 ms/frame.

- **Shape:** 1024x1024 neighborhoods (`Game.World.Neighborhoods`). Local = Chebyshev radius 80, on every MapLayer, around
  the player, every frame. The window centre's neighborhood = Neighborhood tier (divisor 8). The 8
  around it = Borough, loaded but frozen (`SimulatedTierCount = 2`, `SimulationScope`). Further =
  Beyond, unloaded. Terrain and walls are flyweight `TerrainCell`s in `Map`, not entities.
- **Transitions:** `NeighborhoodMembershipIndex`, `ProcessingTierTransitionQueue` (256 entities per
  frame, thaw first), `ProcessingTierQuery` for the seam. Promotion out of Borough runs
  `TimerCatchUp` over each module's `ICatchUpTimers`. Periodic first deadlines are staggered by entity
  id (`FrameDeadline.AfterStaggered`) so timers created together don't fire together.
- **Streaming:** `Map.Unbounded` + `NeighborhoodStreamer` (first system in the frame, 256 units per
  frame). `NeighborhoodRecords` keeps a record per coordinate, its seed derived from the session seed, floor and coordinate (see "Deterministic world generation"); `TestMapBuilder.GenerateNeighborhood` is
  the stand-in generator. Stable `EntityKey`s and `EntityIdentities` let references outlive an unload.
- **Startup reservation:** `WorldSessionBootstrapper` reserves (9 + 3) / 9 of the startup population
  plus 10% before the first frame (136 ms spikes without it, when dense pools still grew linearly).

Decisions (don't re-litigate):
1. Borough is the 8 neighborhoods around the middle one, and it is frozen.
2. Every tier transition is smeared across frames through one budgeted queue.
3. Promotion out of Borough, by any route including teleport, catches up every effect with an active
   timer before the entity rejoins the simulation.
4. No targeting across the simulated/frozen boundary; the player only interacts with Local. NPCs
   can reach the seam, so every tile-targeted effect skips frozen occupants: actions
   (`ActivationEffectResolver`), NPC target choice (`TestCombatBehaviorSystem`), and potions, scrolls and
   wands (`ItemActivationSystem`, added 2026-09-26 after a potion reached an unbuilt skeleton).
5. Exact timers at every simulated tier. Neighborhood speed 1/8, settled in-game.
6. Other MapLayers take the (x, y) neighborhood's tier but are never Local.
7. Population is defined per MOB population template (dense or sparse); neighborhood placement is
   randomized, with relationships between neighbors generated dynamically.
8. Chunk = neighborhood = 1024x1024 tiles; the loaded window is 3072x3072.
9. Catch-up: aura and contact-damage exposures don't accrue while frozen (only effects already
   active catch up); deaths are allowed during catch-up; pending windups are cancelled at freeze;
   regen interleaves between owed ticks, matching live play. No player-only "Local only" targeting
   rule: Local's radius exceeds every action range, so the seam holds by construction.
10. Neighborhood records are kept after their contents are deleted, so a return regenerates the
    same layout with a fresh population, until save/load replaces it.
11. Window shift hysteresis: 64 tiles past the centre's edge. One centre drives both loading and
    tiers.
12. Cache of the 3 most recently dropped neighborhoods, oldest evicted.
13. Stable 64-bit entity keys, never reused. Long-lived references (status-effect sources, killers,
    parties, logs) hold keys; runtime ids recycle immediately (no generations, no quarantine).
    Short-lived references (AI targets, windups, trade, the inspector's selection) stay runtime ids.
    Names and crawler numbers live in an interned identity table addressed by a handle.
    `ActionSource` stays 8 bytes (4-bit kind, 24-bit identity handle or terrain type, 36-bit
    key); a 16-byte source measured ~50% slower `BurningSystem`. Parties are session records of
    member keys, so a member unloaded by distance stays a member.
14. Crawler numbers never recycle or change for an entity, including across unload.
15. Stand-in generation: random terrain and creatures from each neighborhood's own record seed. The
    hallway cross, fixtures, shops and spawn exist only in neighborhood (0, 0). No border walls.
16. Debug-build pacing during streaming (~3 fps while a neighborhood regenerates) is accepted: the
    budget is a fixed, deterministic unit count tuned for Release.

Measured at the end (headless Release, seed 12345, 3072², teleporting 70 tiles into the next column
of neighborhoods at frames 700 and 1400): first shift worst frame 32-35 ms (the teleport frame itself),
second shift worst 12-15 ms with none over 16.67 ms; a shift takes 8-17 s. Steady state
`EcsContext.Update` 1.34 ms/frame. Remaining then: occasional ~17-19 ms gen-1 GC frames (next
paragraphs). A further 17-24 ms frame near a background gen-2 GC was a runtime wait rounded up to
Windows' 15.6 ms timer tick; SDL3 sets a 1 ms timer in the windowed game, and the headless benchmark
now does too.

**Gen-1 pauses during a shift** (closed 2026-11-12, same measurement, world fingerprint unchanged). A
gen-1 pause tracks how many objects survive, not how many bytes: every gen-1 during a shift promotes
about 15 MB, and pauses ran from 1 ms after a burst of large arrays to 10-21 ms after 80-200 frames
of small per-entity objects alone.
- **A cell's one occupant lives in the cell's own slot** (`MapNeighborhood.OccupantSlotByCell`: -1
  empty, an entity id, or below -1 an index into the lists a cell holding several uses). Each
  occupied cell used to hold a `List<int>` and its backing array -- about 216k lists and 258k small
  arrays per 150k skeletons spawned, all kept. Gen-1 pauses went from 5.7-6.7 ms on average (worst
  10-21) to 2.5-2.8 (never over 6.0 in ten runs), the two-shift run from 579 to 525 MB allocated and
  its mean frame from 1.70 to 1.54 ms.
- **Per-frame garbage removed, with no effect on pauses** (it died young): the status-effect damage
  label built on every Burning and Poison tick is cached, and the boxed enumerators in
  `EntityBuilder`, `ManaUse` and `ActivationEffectResolver` are index loops. Steady allocation
  107 -> 62 MB over frames 700-3600 with no shift.
- **Left as they are:** `TimerWheel` slot lists (`TimerEntry[]`, 54 of those 62 MB, kept; promotion
  falls away after frame 4100, which fits each 4096-slot wheel filling once), and about one string
  per spawned skeleton whose source was not found. Server GC and a 256 MB gen-0 budget were tried
  earlier and were worse (55-120 ms pauses).
- **The session's first streamed load** (30 updates after the first teleport) is still 10-29 ms
  headless and was left: 4.8-7.2 ms is the JIT compiling the streamed-load path's 11 methods on the
  main thread, once a session, and 0.7-9 ms is waiting for the plan worker, which happens only
  headless (30 updates pass in 35-90 ms of wall time there, 500 ms windowed).
- **Measuring a shift:** nothing scripts a teleport. A temporary probe in `HeadlessBenchmark` called
  `GameSession.Internals.Teleporter.TryTeleport` before a frame's update, logged
  `GC.GetGCMemoryInfo` per collection and counted `GCAllocationTick` samples by type, beside the
  benchmark skill's `-Gauges`. Three loads take about 750 frames and a shift with evictions about
  2100, so teleport at frames 700 and 1600 over 600-4200.

### Input buffering, instant Dodge, and Stagger

Replaced the "New user input cancels buffered input" TODO. Model follows action-game convention (single-slot
buffer with a short expiry; held movement sampled, taps buffered; dodge cancels windups; hitstun clears the
buffer). Decisions, so they aren't re-asked:

- `Game.Modules.Actions.PlayerCommands` is the only writer of the player's `NextMapPosition`,
  `PendingActionActivationComponent` and `PendingItemActivationComponent`. One slot (move / action /
  consumable) until 2026-12-23, now one for a use and one for a move, each newest-wins; `ExpiryFrames` = 0.25s on the
  simulation clock (pausing doesn't age it; tune after more play). When each is written: "Movement on its own cooldown".
  The Game-side requests stay one-shot -- buffering lives entirely in `PlayerCommands`.
- Writing a command that takes a turn withdraws what the game hasn't taken yet: a use clears an untaken step, a move
  removes an unconsumed activation request (a FreeCast use that moves nobody is no turn, and does neither). A move is buffered as a direction, resolved at write time; a
  blocked newest direction clears the step rather than falling back to an older one.
- Held movement is not a command: with no move waiting, the held direction is written only while the player is at
  rest and no use that takes a turn is pending. Releasing keys cancels nothing. The old 0.25s repeat cooldown and
  the "only while at rest" queue gate in `PlayerMovementController` are gone; the movement cooldown alone paces
  steps. Opposing keys still sum to neutral, and a fresh neutral press clears a buffered step.
- A FreeCast use ignores the lock, so one that's ready is written at once.
  Escape/right-click cancel order: disarm -> clear the buffer -> cancel the windup; each reports "cancelled" so
  a no-op still falls through to the corpse context menu.
- `ActionTiming.CancelsWindup` (`"cw"`, Dodge only): a successful activation cancels the caster's windup and frees the
  lock and movement that windup held, never a lock an attack set, for NPCs too. The Dodge's step is written by the buffer only on the player's
  `ActivationUsedEvent` for that Dodge, so a refused Dodge gives no free step.
- The map's "Inspect" option neither checks nor starts the action lock (2026-11-20; `PlayerActionGate`, which
  only it used, is gone): checking new targets costs only the time it takes to read them.
- `MovementSystem` moves the player every frame (`BeginFrame`) and skips them in its tiered buckets --
  otherwise the player was only visited every 15 frames and a step (Dodge's included) landed up to 0.25s late.
- Stagger = cancelling a buffered action. `Tag.Staggering` (PowerAttack only; keep it rare) makes
  `ActivationEffectResolver.Apply` publish `EntityInterruptedEvent` (`InterruptionCause.Stagger`; Paralysis publishes it as `HeldInPlace`, handled the same way) per target hit, after the dodge skip and never
  for the source. `ActionsModule` cancels the target's windup and **keeps** its lock (the windup's time is
  lost -- that cost is what justifies windup attacks' power); `PlayerCommands` clears its slot. A pending
  Dodge step survives a Stagger, and held movement isn't staggered (a deliberate choice for now: a key held
  through a Stagger still steps once the movement cooldown clears). `WindupCancel.TryCancel(..., releaseLock)`
  is the one cancel path for Escape (release), Dodge (release) and Stagger (keep). Unrelated to
  `FrameDeadline.AfterStaggered`.

### Movement on its own cooldown (2026-12-23)

`PLAN-movement-cooldown.md` holds the full rules. A step no longer waits for the action lock or sets it, and
(since later the same day, replacing that plan's rule that a use waits for the step under way) no use waits for the movement
cooldown, a dodge's included. The two timers are independent: **the action lock delays uses, the movement cooldown delays
steps and dodges, and only a windup holds both.**

- **`MovementCooldown`** (`Game.Modules.Movement`) is the only code that reads or writes it: a deadline on
  `MovementComponent`, its total length, what set it (`MovementCooldownCause`: a step or a dodge) and whether a
  dodge has already paid for the next step. A windup's hold is a deadline of its own beside it (`HeldByWindupUntilFrame`), so
  starting and cancelling a windup mid-step never shortens that step. Nothing ticks.
- **Length:** 30 frames at Dexterity 1 down to 15 at 300, on constants of its own, then `MovementCooldownFrames` modifiers
  (legs and feet), then the diagonal, rounded once. A running cooldown keeps its length. Engineers and Goblin Engineers
  lost the 10-20% faster walk their `ActionLockFrames` modifier used to give; accepted.
- **Timing alone decides what a use waits for**, toggles included:

  | | Action lock | Movement cooldown |
  |---|---|---|
  | Step | ignored | waited for, set |
  | Immediate | waited for, set | ignored |
  | Delayed | waited for, set to the windup's end | ignored; the windup holds steps until it ends |
  | FreeCast | ignored | ignored |
  | Dodge | ignored | waits only for another dodge's; adds a step's length to what is left |

- **A dodge adds, never resets** (`"mc"`, `ActionTiming.UsesMovementCooldown`, FreeCast only and never beside `"cd"`), so
  dodging is never faster than walking. It cancels the step under way and leaves its user on the new tile. Its step is
  taken the frame after the dodge, and a use of the player's that takes a turn is held until then
  (`PlayerCommands.HasPaidStep`): writing one clears the step.
- **A windup holds steps through the frame it resolves on** (`MovementCooldown.HoldsStep`): steps are taken before windups
  resolve, so one taken on that frame would have the windup land from the wrong tile.
- **Every use leaves the walk alone.** `PlayerCommands` writes a step or a use a frame early, for the frame it may go, so
  no frame is lost between two steps. When a use that takes a turn and a step are both
  due on the same frame, the use goes first, from the tile it was aimed from, and the step a frame later. A FreeCast use is written beside a step (`IntentWriter`'s `keepsStep`, `keepsPendingUse`).
- **A walk into range arrives, and uses what it came to use, the frame its tile is reached** and the action lock is clear
  (`PlayerWalk.StopIfArrived`), in the middle of the last step's slide.
- **A waiting use walked out of its reach is refused, spending nothing.** Steps go on while it waits for the lock, so when it
  comes due from another tile `PlayerCommands` asks `TargetResolution.WouldLand` (Resolve itself, never a second aim rule);
  one that would land on nothing is dropped with "No target in reach" at the cursor (`WaitingUseRefused`).
- **A step a use withdraws is given back:** a walk's to the walk, a tapped move's to the move slot until it would have
  expired. A dodge gives back neither, being the newer move.
- **A dodge during a walk's last slide** walks back to the chest or shop for the same purpose, or opens it where the dodge
  lands when that still touches it (`PlayerMovementController.UpdateArrival`). Any other step drops the arrival.
- **Creatures** follow the same timers but decide only between steps, so nothing they use starts mid-step. A locked one is asked only whether it carries on
  with its commitment (`BehaviorArbiter.Continue`): it drinks while fleeing and keeps running, but doesn't wander off
  between attacks. Their cooldown is rounded up to a whole number of visits, so the slide is drawn at the speed it has.
- **Measured** (Release, headless, seed 1, frames 600-3600, 3 runs a side against the `pre-movement-cooldown` baseline; the
  worlds differ, since creatures behave differently): `EcsContext.Update` 1.326 against 1.289 ms a frame, with no
  row past the script's threshold of 10% and 0.02 ms (ab-20261223-180853). A decision costs
  0.88 against 0.87 microseconds. With `--benchmark-player-walk`, 1.320 against 1.314 (ab-20261223-181401). The worst frame
  moved because one-off spikes in `ItemActivationSystem` and `DeathSystem` (about 10-13 ms) fall on different frames; the
  baseline has them too.

### Disabled actions

Replaced the "Disable actions that destroyed body parts make unusable, and show why" TODO. Decisions, so
they aren't re-asked:

- **One rule in Game.** `ActivationQueries.GetBlocker` returns an `ActivationBlocker` -- `NotActivatable` (no
  activator), `MeleeDisabled` (`Delivery.Melee` + `MeleeDisabledComponent`), `NotEnoughMana`, checked in that
  order (structural before transient). `ActionActivationSystem`, `ItemActivationSystem` and
  `TestCombatBehaviorSystem` refuse through it; Presentation reads it through `ActionStateView.GetActionBlocker`/
  `GetItemBlocker`, which resolve the entity's effective action/item (an override's mana cost counts). The
  Presentation-side mana checks are gone.
- **Unavailable vs not ready.** Only a blocker disables: the hotbar dims the slot, arming refuses (key, click,
  double-tap, Inventory "Activate"/double-click), and `ActionTargetingController.Tick` disarms whatever becomes
  blocked while armed. Cooldown and action lock are timers, not blockers: the radial wedge shows them, the slot
  still arms.
- **No silent confirm.** `ActivationQueries.FramesUntilReady` = later of cooldown and (unless FreeCast) lock.
  `PlayerCommands` holds a buffered action until it's 0, and `QueueAction`/`QueueItemActivation` refuse (return
  false, keep whatever was buffered) a command that couldn't be ready before `ExpiryFrames`; `CanQueueAction`/
  `CanQueueItemActivation` ask without queuing. A refused confirm leaves the action armed.
- **Showing why.** `ActivationBlockerText` owns the words and tooltip rows: the hotbar summary (rebuilt when the
  blocker changes), the inventory hover (player's own activatable stacks only -- a sword isn't "deactivated"),
  and an Item Details line (player's own stack, rebuilt when the blocker changes). `UiInputController` shows
  `MouseCursor.No` over a disabled hotbar slot and over the map while the armed action can't be confirmed
  (`MapWindow.IsArmedConfirmRefused`); both are checked ahead of the stationary-mouse shortcut and re-run the
  hover hit test the frame they end.
- **Melee wording is generic** ("No usable arms or hands") until actions declare the parts that perform them.
  Known weakness: regen lifts a 0 HP part within frames, and `BodyPartEffectsSystem` scores once a second, so
  the melee block is rarely seen -- TODO "Body part disablement that lasts".

### Pool sizing and the memory report

Landed 2026-09-18 as phases 0-1 of "Deferred-build NPCs and shared definition data" (`TODO.md`).

- **Memory report:** `--diagnostics=memory` with a benchmark range (headless or windowed) writes
  `Log/diagnostics/memory-<timestamp>-<pid>.json|txt` through `PoolMemoryReport`: per pool its count,
  estimated MB, distinct values when the range opens, and the share of surviving holders whose values
  changed by its close; plus allocation and collections before the range, live heap and peak working
  set. `Invoke-MemoryReport.ps1 [-Compare]` in the phase-performance-testing skill drives it. Values
  are compared field by field: a bitwise comparison read padding bytes as changes
  (`AbilityScoreComponent` showed 98.7% changed instead of 0%).
- **Paged entity index:** Packed and Multi pools index entities through `EntityPages` (1024 ids per
  page; since 2026-11-11 a page is freed with its last holder into spares the next claim reuses, and a
  Multi pool's entity versions come from one counter per pool, so a released entity reads 0 and never
  sees an earlier version again).
  `maximumEntityCount` registration overrides were removed; `ResizeEntityCapacity` only grows page
  tables for them. Direct pools stay flat.
- **Dense growth:** x1.5 (`DenseCapacityGrowth`, minimum 16) from `InitialComponentCapacity` (1024) or
  a registration's own `initialCapacity`, instead of a fixed 220k initial size and step.
- `BackgroundComponent` moved from Direct to Packed (no writers today).
- **A sparse pool's floor** (2026-11-07): a Packed or Multi pool costs its page table (8 B a page of the
  entity capacity, about 7.5 KB at the 3072² reservation), one page per id range a holder falls in (4 KB
  Packed, 12 KB Multi -- `EntityChain` is 12 B) and its starting dense capacity. That floor is why a pool
  with one or two holders tops a Bytes/holder sort; every sparse pool together is under 2 MB. An explicit
  `EnsureCapacity` sizes the table exactly (EntityManager already chose the growth step; only growth
  through `GetWritable` doubles), and pools with a handful of holders pass a small `initialCapacity`
  (shops, the test dummy, containers, pending activations): -409 KB, same world. Freeing a page when its
  last holder leaves was rejected: the pending-activation pools (~90 pages each, empty most frames) are
  added and removed on every activation, so each would become a 4 KB allocation.

Measured (seed 1, 3072², Release, same world both sides): pools 1,498 -> 1,236 MB, live heap 2,424 ->
2,162 MB, peak working set 5.34 -> 3.69 GB, allocated building the world 9.7 -> 5.0 GB. Frame cost
headless A/B: `EcsContext.Update` +2.3%, inside the baseline's 3.9% spread; lookup-heavy systems
(`MovementSystem`, `TestCombatBehaviorSystem`, `BurningSystem`) read 3-5% higher, each inside its own
noise -- the paged lookup's extra load, worth re-checking as later phases add lookups.

### Creature definitions, spawn records and BlueprintContext

Landed 2026-09-18 as phase 2 of "Deferred-build NPCs and shared definition data" (`TODO.md`).

- `Game.Creatures`: `EntityDefinitions` (race and class tables, `ushort` ids from 1, 0 = empty slot,
  keyed by Guid, a re-registered Guid replaces in place) filled by `EntityPartsModule`;
  `SpawnRecipe` (two race and two class slots); `SpawnRecordComponent` (recipe + `uint` seed,
  12 B, Direct pool).
- `EntityFactory.Build(recipe, seed)` reseeds one `SeededRandom` (xoshiro256**, reseedable without
  allocating; `System.Random(seed)` allocates its state per construction) and runs race parts, then
  class parts, then writes the spawn record. The main population spawns through it with a seed drawn
  from the neighborhood's population sequence. Every other entity went through this too once the
  one entity factory landed -- see "One entity factory: every entity is parts plus a seed".
- `IBlueprint.Build(BlueprintContext)`: component manager, entity id, `Rolls`, `EntityKeys`. Blueprints
  take nothing a build depends on through their constructors, so definitions hold one shared,
  stateless instance each. Replaced blueprints that captured a `MathUtility`/`EntityKeys` at
  construction, which made "roll only from the creature's sequence" a convention instead of a type
  guarantee.
- `CreatureDefaults` rebuilds a spawn record in a staging world: every module configured and built a
  second time before the real configuration (the dry-run pattern), with its own random sequence and
  key table, systems never run. `CreatureDefaultsTests` proves populated creatures rebuild exactly,
  apart from what population writes after the build (position, action-lock stagger, tier, crawler
  number), with a negative control so the comparison can fail.

Decisions: composition archetypes were rejected (dozens of races and classes, 1-2 each, and ability
scores 1-300 explode any shared race+class key); data is classified by what it varies with -- see the
`TODO.md` entry. The class-slot model (`ClassSlots`/`ClassMembership`/`ClassQueries`, the class-grant
`ActionSource` kind, advancement rules) moved to phase 4 because nothing consumes it before then.

Changing how creatures roll changed the world once: seed 1's headless fingerprint went from
`454135E5C67D1588` to `E2D7F9B469DCAB34`. Pools +13 MB (the spawn-record pool); frame cost unchanged.

### Window-shift tier drain: chunk-bucketed stripe sets rejected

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

### Teleports

`Game.World.EntityTeleporter` is the one teleport path (gameplay, Admin Mode's "Teleport here"). It
refuses anything but a free cell of the loaded map, builds a skeleton first, drops the movement destination, cancels a windup, and records the move
through `SpawnMoves` so it is safe between frames, mid-frame or from Presentation.

Cost of the teleport frame, measured with a probe (Release, straight shift): ~10 ms of Local square
walks (the promote walk 4.3-4.7 ms, 1.2-1.4 ms of it skeleton builds; the demote walk 5.2-6.4 ms),
since a teleport walks both full squares where a step walks only their edges. The first window shift
of a session adds ~20 ms of JIT compilation in the streamer's shift handler; later ones cost
0.3-0.5 ms. Hiding the ~9.5 s thaw of a Borough destination is the "Teleport countdown with a window
anchor" TODO.

### Asynchronous neighborhood generation

Landed 2026-09-26 in three phases. A window shift in the Debug build dropped the game below 60 fps
for ~6 s (90 ms frames), most of it the streamer; a probe showed ~55% of its work was decidable
without touching the world.

- **Plan on a worker, apply on the main thread.** `TestMapBuilder.Plan` decides a neighborhood as
  a `NeighborhoodPlan` -- its layout written into detached stores (`Map.CreateLayout` ->
  `NeighborhoodLayout`, which reads only the map's fixed depth and bounds), each row's aura cells
  (`TerrainAuraSources.ByRow`), and the ordered spawn list -- from the record alone. The streamer then
  loads the stores whole (`Map.LoadNeighborhood(layout)`; an already loaded neighborhood copies the
  terrain in and keeps its occupants, for startup), announces each row with `TerrainLoadedEvent`
  carrying its aura cells (both aura grids splat from the list, nobody scans), and spawns the list
  under the same unit budget. `TerrainRegistry`'s sprite-variant cache is filled at builder
  construction so the worker only reads it.
- **Fixed start.** A load is planned from the moment it is queued and may start `StartDelayFrames` (30)
  streamer updates later; if the worker isn't done then, the main thread waits. So streaming depends on
  frames only: a seeded run is identical every time, and Debug and Release now simulate the same world.
  Readiness counts the streamer's own updates, not `EngineTime.FrameCount`, which is the same in the game
  and lets tests pump the streamer directly.
- **Workers start at the next streamer update**, not in the shift handler: starting them mid-frame put
  them alongside the teleport frame's ~10 ms Local walk and cost it ~7 ms (Release).
- **Cancellation.** A load dropped before it starts cancels its worker; the plan uses the record's
  `PendingPopulationSeed` and counts it (`NextPopulationSeed`) only when the load starts, so turning back
  leaves the neighborhood's next population unchanged, as before async.

Decisions (don't re-litigate):
1. The budget stays in deterministic units, not wall-clock time (a time budget makes shifts
   non-reproducible).
2. The delay is 30 updates, ~500 ms at 60 fps (~483 ms of it for the worker, which starts an update
   late). Slowest plans measured: 317-325 ms windowed Debug, up to 390 ms headless Debug, 110-131 ms
   Release; 20 updates (317 ms) would stall windowed Debug. A longer delay only makes the frozen ring
   appear later, so err long. It counts frames, and a headless run goes faster than real time, so a
   headless Debug run can occasionally wait (once in three runs, 14 ms); the paced game doesn't.
3. Unloading still scans rows for aura terrain on the main thread (only evictions pay it).
4. The aura splats stay on the main thread. Precomputing each neighborhood's aura-grid contribution on
   the worker and merging it was considered (~2.2 ms/frame in Debug after a shift) and rejected.
5. Both per-frame caps are halved, `NeighborhoodStreamer.DefaultBudgetPerFrame` and
   `ProcessingTierSystem.DefaultTransitionsPerFrame` 512 -> 256: what remained after async was main-thread
   work only (spawns, builds, splats), so the lever left was spreading it thinner. The same work over
   twice the frames: the simulation settles ~568 frames after a shift instead of ~284, loads finish at
   ~980 instead of ~520. Hiding the longer settle is the countdown TODO, which waits on a teleport visual
   effect.

Windowed Debug, after a teleport, simulation ms/frame average / worst per 2 s, caps 512 -> 256:

| Seconds after | 512 | 256 |
|---|---|---|
| 0-2 (includes the teleport frame) | 14.9 / 40.0 | 11.3 / 38.2 |
| 2-4 | 11.2 / 30.9 | 9.3 / 13.4 |
| 4-6 | 6.4 / 13.3 | 9.6 / 15.0 |
| 6-8 | 9.0 / 23.2 | 9.0 / 20.8 |
| 8-10 | 5.5 / 11.5 | 6.3 / 15.5 |
| 10-12 | 4.9 / 7.9 | 8.2 / 21.6 |
| 12-14 | 5.0 / 8.4 | 6.8 / 11.4 |

Frame cost across a whole range is unchanged (headless A/B, Release, nothing flagged).

Measured (headless, seed 1, 3072², teleports east and back, A/B against the pre-async build): streamer
-58% Release / -62% Debug, `TerrainLoadedEvent` -41% / -51%, other systems flat, worst frame unchanged
(the teleport frame). Windowed Debug: worst frame 90 -> 40 ms, and the run keeps real time. Streaming
settles 31 frames later (the delay); the tier drain is unchanged. The world differs from before (loads
start later), identically every run.

### Creature skeletons: building an NPC when it is first simulated

Landed 2026-09-22 as phase 3 of "Deferred-build NPCs and shared definition data" (`TODO.md`). What a
skeleton holds, when it is built and what may touch one is in `CLAUDE.md`'s Blueprints section.

- **Appearance moved into the race definition** (`CreatureAppearance`): glyph, sprite set, names and
  description, with the per-creature variant hashed from its seed rather than drawn from its rolls.
  That is what lets a skeleton draw and name itself exactly as it will once built, and why the race
  blueprints no longer roll a name or sprite. A race's intrinsic `NonBlockingComponent` (Ghost's
  phasing) moved there too: occupancy can't wait for a build.
- **The build hook is `TierChanging`, a new event ahead of `TierChanged`.** Found by the Debug guard on
  its first run: `LocalTierRoster` handles `TierChanged` and reads the movement pool, so building
  inside a `TierChanged` handler was already too late for whoever subscribed earlier.
- **Spawn moves are recorded a frame later.** `CreatureSkeletons` is registered first in the frame and
  replays each build's spawn move then; recording during the tier drain throws, because that runs
  after the consumers have read this frame's moves. Each pending move carries its `EntityKey`, so one
  whose creature was destroyed in between is skipped instead of searched for on every destruction.
- **Aura exposures:** `AuraSystem`'s occupant scan now skips unsimulated occupants, which
  is what decision 9 of the world-scaling work already said; a promoted creature is granted when its
  build records its spawn.
- **Evictions before promotions** (`PromotionsHeld` / `IsEvictingBuiltCreatures`): without it, a shift
  built the new centre before the old one was destroyed, peaking at four built neighborhoods instead of
  three and needing a bigger startup reserve to avoid resizing the largest pools mid-drain (one 30-60
  ms frame on each of the first three shifts). Holding for the *whole* eviction cost 11 s before the
  new centre came alive, so an eviction destroys its built creatures first, ahead of its other work,
  and only that part holds promotions.

Measured (Release, seed 1, 3072², against the pre-phase-1 baseline): pools 1,498 -> 398 MB, live heap
2.42 -> 1.19 GB, peak working set 5.34 -> 1.72 GB, allocation building the world 9.7 -> 1.9 GB. Six
teleport-driven window shifts: worst frame after the teleport 14-15 ms (baseline 14-25), p99 9.5-10 ms
(baseline 9.5-12.7), promotions complete ~5.4 s after a shift (2.4 s without the eviction hold).
Steady-state `EcsContext.Update` +2.6%, nothing flagged, different worlds either side.

### Compact per-instance layouts (phase 4)

Phase 4 of "Deferred-build NPCs and shared definition data" (`TODO.md`), landing one component group
at a time. Each step is A/B'd for pool memory and frame cost; the pool kinds themselves turned out to
cost more than the values in them.

- **Appearance is packed, not direct** (2026-09-22). `SpriteComponent`, `DisplayTextComponent` and
  `GlyphComponent` were Direct pools, sized by entity capacity (654k) while only the ~73k built
  entities hold them: 65 -> 15 MB with no change to what is stored or to naming semantics. A Direct
  pool is only right for a component most entities have, and since skeletons landed almost nothing is
  in that category.
- **Ability scores are one struct per entity** (2026-09-22). `AbilityScoreComponent` was a
  MultiComponentPool entry per `AbilityScoreType`, so an entity's seven scores cost seven chain
  entries and their per-entity bookkeeping: 36.6 MB for 3 MB of values. `AbilityScoresComponent` holds
  every score as two `[InlineArray]`s of `ushort` (bases and precomputed totals) plus a `granted`
  bitmask, in a packed pool -- 9.1 MB. The bitmask is what keeps "never granted" distinct from zero,
  which readers like `DodgeEffects` and `PotionCooldownEffects` fall back on. Reads still go through
  `AbilityScoreQueries.TryGetComponent`, now a pool lookup plus an index instead of a chain walk, and
  hand back an `AbilityScoreValue` so call sites were untouched. `SimpleHealthRegenSystem` and
  `ComplexHealthRegenSystem`, which read Constitution on every visit, came down 24% and 13%.
- **Race and class are slots of definition ids** (2026-09-22). `RaceComponent`/`ClassComponent` each
  repeated a Guid, a name and a description per entity -- 12.1 MB for four distinct races.
  `RaceSlotsComponent`/`ClassSlotsComponent` hold two `ushort` `EntityDefinitions` ids instead (a
  creature has one or two of each; a third is dropped rather than growing the component for a case
  that doesn't exist), and names come from the definition. A blueprint writes its own id, so
  `BlueprintContext` carries the session's `EntityDefinitions` -- which also means a race blueprint
  built against definitions that never registered it now throws instead of silently producing a
  raceless creature. `TestCombatBehaviorSystem` compares slot ids rather than walking a chain for a
  Guid (-5%), and `InspectionWindowContent` resolves both names through the definitions.
  The membership pool the player's class exceptions need is not here: nothing grants a class at
  runtime yet, so two slots hold everything that exists (see `TODO.md`).
- **Actions come from race and class definitions** (2026-09-22). Every Goblin held three
  `ActionInstanceComponent`s naming the same three actions with the same shared overrides: 219,619
  entries, 13 distinct values, 34.3 MB. Those grants moved onto the definition as `ActionGrant`
  (`RaceDefinition.Actions`/`ClassDefinition.Actions`), so a creature holds nothing for them --
  `ActionInstanceComponent` survives only for an action granted to one entity alone (a wand, a
  learned scroll: 4 entries in a full world). `EntityActions` is the single read surface, resolving
  an entity's own grant first, then its races', then its classes', and falling back to the catalog
  definition; `ActionInstanceQueries` is gone. Cooldowns left the action entirely: nothing holds a
  deadline until an entity actually uses an action that has one, and then it is an
  `ActionCooldownComponent`. `TestCombatBehaviorSystem` -16%, the whole `EcsContext.Update` -9%.
  Two consequences worth remembering: a definition-granted action is not a component, so it does not
  appear in the admin component dump (its race does), and `EntityFactory` grants mana for a
  definition's mana-costing action the way `ActionGrantEffects` does for an explicit one.
- **Class membership is storage ahead of its consumer** (2026-09-22). `ClassMembershipComponent`
  (class id, grant kind, acquisition order, expiry floor) sits beside `ClassSlotsComponent` for the
  player's rules that two slots cannot express, with `ClassQueries` reading slots and memberships as
  one ordered set and `ClassEffects` routing a grant to a slot when it is permanent and one is free.
  Nothing grants a class at runtime yet; it is unit-tested rather than exercised, at the user's
  request, so the floor-end event and class-selection UI have something to build on.
- **Body parts are a race's templates plus what a fight changed** (2026-09-22). `BodyPartComponent`
  held a name, type, vertical position, maximum health and vitality per part per creature -- 167,937
  components, 26.4 MB, for 3,439 distinct values. Those fields are the race's body plan, so they moved
  to `RaceDefinition.BodyParts` (`BodyPartTemplate`, which the race blueprints already authored), and
  a creature holds only `BodyPartStateComponent`: current health, a disabled bitmask and a regen
  lockout per part, in `[InlineArray]`s capped at 16 parts, created the first time anything happens to
  it. An untouched creature holds nothing and reads as every part at full health.
  `EntityBodyParts` is the one read and write surface (`Parts` walks templates and state together
  without allocating), and a part's handle is now its id -- its index in its own body plan, stable for
  its lifetime and already what `BodyPartBurningTimerComponent` names -- rather than a pool dense
  index. `BodyPartSelection` returns part ids; `ComplexHealthDamage`/`ComplexHealthHeal`/
  `BodyPartDamageEffects`/`MaximumHealthShift`/`ComplexHealthRegenSystem`/`BodyPartEffectsSystem`/
  `BodyPartBurningSystem`/`PoisonSystem` and the health UI all follow.
  Two consequences: `ComplexHealthRegenSystem` and `BodyPartEffectsSystem` are now driven by the state
  pool rather than "has a body plan", so their per-frame population is the creatures something has
  actually happened to, not every Complex creature; and `MaximumHealthShift` takes the session's
  `EntityDefinitions`, because a shift has to know the body plan to move each part with its own
  maximum.

  A first cut of this regressed the whole simulation 20%: reading a part went through TryGetReadonly,
  which copies the 132-byte state component, once per part, and the templates were indexed through
  IReadOnlyList. Reading state by its dense slot (a ref, no copy), resolved once per enumeration, and
  holding the templates as an array put it back -- worth remembering for any other flyweight read on a
  hot path.
- **A creature is named and drawn by its race** (2026-09-23). Every creature carried a
  `DisplayTextComponent`, `GlyphComponent` and often a `SpriteComponent` holding what its
  `CreatureAppearance` already said -- 65 MB of pools for a dozen distinct values. `CreatureAppearance`
  is now only read, never applied: `CreatureNaming` resolves a name and description (own component,
  else race appearance plus class names) and `MapViewQuery`'s existing skeleton fallback became the
  general path for drawing. Holding one of the three now means "called or drawn differently from its
  race" -- the player, a shop, a chest, a renamed corpse, a test fixture: 73,207 holders became 7.
  `ActionSource.FromEntity` takes the session's `EntityDefinitions` so a killer is still named, and
  it resolves through a static, allocation-free path because it runs on every hit.
- **The memory report had to learn about inline arrays.** Its fieldwise comparer used
  `EqualityComparer<TField>.Default` per field, and every built-in equality on an `[InlineArray]`
  struct throws; those fields are compared and hashed over their bytes instead, which is exact for
  them (contiguous elements, no padding) while ordinary fields stay field-by-field so struct padding
  still can't read as a change.

Phase 4 complete: pools 397.7 -> 238.7 MB, peak working set 1,717 -> 1,508 MB, allocation building the
world 1,922 -> 1,602 MB, one collection fewer at every generation, and steady-state `EcsContext.Update`
down 9-12% across runs, with `TestCombatBehaviorSystem` -15% and no regression above threshold.

The last two steps each cost a round of measurement before they were clean, in the same way: body
parts made every melee hit and burning tick build a BodyPartView per part to pick one (BurningSystem
+20% once the machine was quiet enough to see it), fixed by selecting over a disabled-bits mask; and
the first naming cut built a resolver object per damage source, fixed by a static resolve. A flyweight
read is only free if reading it allocates nothing and copies nothing.

Body parts also changed the order parts are visited in -- a race's template order rather than the
pool's chain order -- so random and tie-broken part picks land differently and the seed-1 world
diverges slightly: 0.9% fewer deaths over 50 s, every other pool within a few percent. Beyond that,
the headless fingerprint covers each pool's name and count, so a change of pool kind or shape changes
it even when the simulation is identical -- compare the per-pool counts in the two memory reports to
tell those two cases apart.

### Per-instance shrink (phase 5)

Phase 5 of the same entry: the components that stayed per-entity, made smaller rather than shared.

- **`InventoryItemStackComponent`, 56 -> 24 B** (2026-09-23), the largest pool in the game at 584,429
  stacks: 133.5 -> 74.6 MB. Its two `Guid`s were 32 of those bytes. The item definition id is interned
  to a `ushort` handle (`ItemIds`, the same append-only shape as `EntityIdentities`) and exposed as the
  same `ItemDefinitionId` property, so no caller changed. The stack instance id became a `uint`
  counter, which did ripple: it is the id a hotkey binding, a pending activation, a drag payload and a
  shop transfer all carry, and `IHotkeySlotBinding` had to become generic in its id type because an
  action is still a catalog `Guid` while a stack is now a counter. `FirstAcquiredUtcTicks` became a
  4-byte `AcquiredSequence` counter -- the "recently acquired" sort only ever needed the order, and
  building a stack no longer reads the clock.
- **`MovementComponent`, 40 -> 32 B**: `TargetMapPosition`/`NextMapPosition` are stored as sentinel
  positions (`TransformComponent.UnplacedCoordinate`) and still read as `Vector3Int?`, so the 4 bytes
  of padding each `Vector3Int?` spent on its flag are gone and no call site changed.

Pools 397.7 -> 178.0 MB against the pre-phase-4 baseline, peak working set 1,717 -> 1,389 MB,
allocation building the world 1,922 -> 1,477 MB, `EcsContext.Update` -8.5% with no regression above
threshold.

What is left in that pool is the `ItemDefinition? Override` reference (8 of the remaining 24 bytes):
moving it out needs a side table with a real owner, since a stack can be removed by its entity being
destroyed. See `TODO.md`'s "Component size audit".

### One entity factory: every entity is parts plus a seed

The last phase of the same entry (2026-09-23). Population creatures spawned through `EntityFactory`
with a spawn record; fixtures, shops, the chest, the test dummy and the player called blueprints
directly and got none, so they could never be deferred, rebuilt or saved as "definitions + seed".
Now there is one path for all of them.

- **One id space for every kind of part.** `EntityDefinitions` (was `EntityDefinitions`) still holds
  a typed `Races`/`Classes` table and gained `Objects`, but all three draw ids from one shared
  allocator, so a recipe slot can hold any of them without saying which kind it is. Each table keeps
  its own lookup array over that shared space, holding null where another kind's definition sits, so
  reading a race by id is still an array index and an id of the wrong kind reads as "not registered
  here" with no type check. `ICreatureDefinition` became `IEntityPartDefinition`, with `NonBlocking`
  on the interface (an object part can make an entity phase or share a cell too) and a nullable
  `Blueprint` for a part that only declares shared data.
- **`ObjectDefinition`** is anything that is neither a race nor a class: a whole entity with no race
  (`GeneralShop`, `PotionShop`, `TreasureChest`, `TestDummyBlueprint`), or a modifier layered on top
  of race and class parts (`PlayerKit`, `StationaryPart`, `LongDescriptionPart`, `GoblinEngineerPart`,
  and the blueprint-less `OccupancyParts` Tiny/Phasing, which are nothing but a `NonBlockingKind`).
  An object part grants no definition-level actions: those are reached through the race and class
  slots an entity holds, and an object part is in neither.
- **`SpawnRecipe` became `SpawnRecipe`**: the same four `ushort` slots, now generic parts in build
  order rather than two races and two classes, so `SpawnRecordComponent` stays 12 bytes for every
  entity in the world. A shop is one part; the player is Human, Tank, `PlayerKit`; a tiny goblin is
  Goblin plus Tiny. `EntityDefinitions.TryGetAppearance`/`NameFor` scan the slots for the first race
  (or, for a name, the first object) instead of reading fixed positions.
- **`EntityFactory` became `EntityFactory`** and grew the spawning half: `Spawn` creates the entity
  through `ProcessingTierResolver.CreateEntityAt` (so it is born tiered), builds it or defers it to a
  skeleton, places it, records the spawn move and destroys it again if it landed off the map;
  `SpawnInto` does the same into an id the caller already reserved (the player). The build half is
  unchanged in shape and still works with only a `ComponentManager`, which is what lets
  `CreatureDefaults` rebuild a record in its staging world. `GameBootstrapper` builds the one instance
  and wires `Skeletons` onto it afterwards, since `CreatureSkeletons` is built around the same factory.
  Only a recipe with a race can be deferred -- a skeleton draws and names itself from a race's
  appearance -- so shops and the dummy are always built at spawn.
- **`TestMapBuilder` and `FloorBuilder` stopped touching blueprints.** Every fixture is a recipe
  spawned like the bulk population; the ~90 lines that hand-built entities and then removed a
  component, retyped a description or added a `NonBlockingComponent` are gone, along with
  `StaggerActionLock`, `PlaceAt`, `CreateEntityAt` and `ContextFor` (the factory owns all of them).
  A fixture's layer is now named at its call site rather than inherited from whatever its parts
  merged, because the position has to be known before the entity exists for it to be born tiered.
- **The player is a recipe too.** `PlayerKit` became `PlayerKit`, the last part of
  `FloorBuilder.PlayerRecipe`, and no longer allocates the crawler number -- `CreatePlayer` merges
  `CrawlerComponent` after the spawn, the way `TestMapBuilder` already did for a rolled NPC crawler,
  since a session's number range is a property of the run rather than of what the player is made of.
  That also leaves `PlayerKit` stateless like every other blueprint.
- **`BlueprintVariantSet` is gone** (no production caller since it was written). `CompositeBlueprint`
  stays, narrowed to composition *within* one definition's blueprint -- a shop's shell plus its stock;
  composing definitions is the recipe's job now. `GoblinEngineerPart` became `GoblinEngineerPart`,
  holding only the name and the extra cooldown reduction that the Goblin and Engineer parts don't.

The starting neighborhood's fixtures now draw their rolls from their own per-entity seed rather than
from the neighborhood's shared population sequence, so a seeded world differs slightly from before in
that neighborhood. Pools, working set and allocation are unchanged (178.0 MB, 1,391 MB, 1,477 MB) and
the frame A/B showed no regression (`EcsContext.Update` -3.9%, inside the baseline's own spread).

The spawn record is also the save format for an untouched Beyond neighborhood (part ids + seed), with
a built entity saving its per-instance deltas on top. See `TODO.md`'s "Save and load Beyond
neighborhoods".

Decisions from the entry that still govern this area: a frozen entity holds only what it needs to
exist until it is promoted or interacted with (interaction = any gameplay read or write; presentation
never builds one); a built entity is never returned to a skeleton; admin inspection shows a frozen
entity's defaults rather than building it; and data is classified by where its variation comes from --
definition-level data in the definition tables, seed-derivable instance data regenerated rather than
stored, and only genuinely mutable instance data in compact per-entity structs.

### Blueprint composition: one definition kind, includes, one-id spawn records

Landed 2026-09-25, replacing the "Blueprints, SpawnRecipe and EntityFactory are too rigid to build on"
`TODO.md` entry. The four-slot `SpawnRecipe`, the race/class/object tables and `CompositeBlueprint` are
gone; what replaced them is in `CLAUDE.md`'s Blueprints section. Six phases, each tested in game.

- **One kind of definition.** A race is a `BlueprintDefinition` with a race facet, a class one with a
  class facet; everything else -- a whole entity, a shop's stock, a trait -- is a plain definition.
  Composition is `Includes`, to any depth: `GoblinEngineer` = Goblin + Engineer + its own step,
  `GoblinForeman` = GoblinEngineer + Boss. That also absorbed `CompositeBlueprint` (a shop is its shell
  plus its stock by include) and ended "first race wins / append every class" as conventions spread over
  readers: `ResolvedBlueprint` computes them once.
- **Interned records, not inline slots.** `SpawnRecordComponent` is (blueprint id, seed) = 8 B, down from
  12, and has no part limit. The alternatives priced in the TODO entry (inline slots plus overflow,
  composite ids in slots) were dropped once composites existed: one id already stands for any list.
  Runtime combinations are interned by `BlueprintRegistry.Compose` under a SHA-256-derived v8 Guid of
  the ordered include Guids, so the same combination is the same blueprint in every session and a save
  can record its includes.
- **Decisions confirmed by the user before it started:** "required components" (Transform, DisplayText,
  Glyph, Sprite, ProcessingTier) means *resolvable*, not stored -- appearance lives on the definition and
  is checked at spawn (`IsSpawnable`), and the per-entity display components mean per-instance overrides
  only; applying a blueprint at runtime never rewrites the spawn record (a built entity saves its deltas
  on top of it anyway); deferral stays "includes a race" (a skeleton shop would have no `ShopComponent`
  while visible in the frozen Borough).
- **Appearance rules.** Each field an `AppearanceFacet` sets replaces what came before, except that a
  second race is ignored, so a hybrid looks, is named and spawns on the layer of its first
  race (its size too, until "Changing size" averaged the two, 2026-12-24) -- chosen over blending glyph colours, which the plan had proposed, for one predictable rule. An
  explicit `Name` replaces the composed one outright (the player, the shops); otherwise the seeded
  display name is followed by each class and `NameSuffix`. The player's and the shops' sprite variants
  moved from `Rolls` to the seed hash, which shifted later rolls: seed 1's headless fingerprint went
  `DA8D46E71253AA29` -> `C7216D808D8BF25F` (phase 2) and stayed there through phase 5.
- **Actions from any definition.** `ResolvedBlueprint.Actions` merges every part's grants, later
  replacing earlier by action id, so a composite can override its race's attack. `EntityActions` reads
  the entity's own grants, then its blueprint's (through the spawn record, no race slots), then classes
  gained at runtime that its blueprint didn't build -- a class slot also holds spawned classes, and a
  composite's override of a class action must not come back un-overridden through the slot.
- **The call side.** `SpawnRequest` (blueprint + x/y; layer, size and seed default from the blueprint and
  the factory's own runtime sequence; `Crawler`; a reserved id). The crawler allocator and a runtime seed
  reach the factory through `GameBootstrapper.Build`; a Crawler request without an allocator is refused,
  not silently left uncrawlered. Population still passes its own seed, then its crawler roll, in the same
  draw order as before, so worlds were unchanged by this.
- **Runtime.** A `FrameEventBuffer` throws on a write after its read, so a spawn from a system mid-frame
  used to be impossible. `SpawnMoves` (first in the frame, over `FrameEventBuffer.TryRecord`) records a
  spawn move now if the frame's moves are unread, else first thing next frame; it replaced
  `CreatureSkeletons`' own replay. `EntityFactory.Apply` layers a blueprint onto a live entity -- see
  `CLAUDE.md` for what it skips and what takes effect. `GameModuleContext.EntityFactory` is set after
  every `Configure`. Adding to a stripe set mid-iteration is safe (a system iterates a span over the
  bucket's current array), so no deferral was needed there.
- **Admin tools, kept.** Admin Mode's map context menu has "Spawn here >" and "Apply >"
  (`Game.Admin.BlueprintAdminCommands`, one of `AdminTools`' command sets). `ContextMenu` gained submenus for them (`ContextMenuOption.Opening`),
  swapped in on the menu's next update rather than inside the click, which would recycle the row being
  clicked. The user asked to keep these as a standing test tool.
- **`IBlueprint` is gone.** Every blueprint is a static class holding `Id`, `Name` and its `Definition`;
  a build step is its own `private static void Build(BlueprintContext)`, referenced as `Build = Build`
  (`BlueprintDefinition.Build` is an `Action<BlueprintContext>`), and a pure composition leaves it null.
  Before this, a blueprint with a step was a sealed class implementing `IBlueprint` and one without was a
  static class, so a file's shape depended on whether it had a step. A static method also makes "a
  blueprint holds no state" a compiler guarantee rather than a convention.
- **Moved while here:** the definition types from `Game/Creatures` to `Game/Blueprints`; `SpriteManifest`
  from `Game/Blueprints` to `Game/Sprites` (a sprite catalog shared by Game and Presentation, not a
  blueprint); `EntityPartsModule` became `BlueprintsModule` (same module Guid).

Measured (Release, seed 1, 3072², frames 600-3600). Memory against the one-entity-factory figures above:
pools 178.0 -> 174.3 MB (the spawn-record pool 15.6 -> 11.9 MB), peak working set 1,391 -> 1,372 MB,
allocation before the range 1,477 -> 1,479 MB; `DisplayTextComponent`/`GlyphComponent`/`SpriteComponent`
hold nothing in a populated world. Frame A/B, headless, 3 runs per side against the saved 2026-09-22
baseline (which predates the skeleton and one-factory work too, and simulates a different world):
`EcsContext.Update` 1.84 -> 1.68 ms/frame (-9%), no system flagged as a regression. The action-lookup
systems (`TestCombatBehaviorSystem` -16%, `ActionActivationSystem` -16%) got cheaper, not dearer.

### Skeleton data and applied blueprints

Landed 2026-09-26, one phase, following the composition work above.

- **One skeleton list, in the factory** (`EntityFactory.SkeletonComponentTypes`), read by the access
  guard and startup's pool reservation. A type is on it only if its value is declared on the definition
  or set by the spawn, and something needs it on unbuilt entities. `BuildSkeleton` writes those from
  definitions -- now including an unplaced transform on the blueprint's layer and size -- and no build
  step writes one: the seven blueprints that merged a `TransformComponent` stopped, `EnsureBuilt` no
  longer puts the skeleton's transform back, and `BlueprintSkeletonTests` fails if a build step ever
  changes a skeleton component (with a negative control, and an unusual footprint so even a same-sized
  transform merge shows). `BuildBody` became `BuildComplete`.
- **Race and class stayed off the skeleton.** Considered and dropped: no reader needs them on an
  unbuilt entity (drawing and naming go through the spawn record; everything else only sees built
  entities), and they would have cost ~4-5 MB of race slots.
- **Applied list.** `AppliedBlueprintComponent` (Multi pool: part id + application order) records every
  part `Apply` builds; `Apply` skips what the entity spawned with or already had applied, so a part is
  never built twice -- merge policies that aren't idempotent (averaging, concatenation) would otherwise
  merge a part into itself. Different parts still merge as before. Applied parts' actions, class names
  and name suffixes are read through the list, so `Apply` no longer grants per-entity actions and
  `EntityActions`/`CreatureNaming` (now `EntityNaming`) no longer read class slots or memberships. Action order is now own
  grant -> applied parts (latest first) -> spawn blueprint: an applied part is later than everything
  the entity spawned with, so it wins, which reverses the earlier "runtime classes after the blueprint".
- **Crawler numbers wait for simulation.** `SpawnRecordComponent` became (blueprint id, `SpawnFlags`,
  seed), still 8 B with the flags byte in former padding; `BuildComplete` assigns the number on first
  build. The allocator got its own sequence (session seed, salted): assigning at promotion from the
  session's shared sequence would have made later neighborhoods depend on when the player walked where.
  Admin inspection of an unbuilt crawler (the staging rebuild) shows no number.
- **`Game.Creatures` became `Game.Spawning`** afterwards: everything in it (the factory, spawn requests
  and records, `SpawnMoves`, the applied list, admin commands) serves every entity, not only creatures.
  `CreatureNaming` became `EntityNaming` and `CreatureDefaults` became `SpawnRecordRebuilder`;
  `CreatureSkeletons` and `SkeletonAccessGuard` kept their names, since only creatures are deferred.
  Earlier entries in this file use the old names. The fingerprint hashes each pool's full type name, so
  the move alone changed it (to `75A930BD5397AB52`) with the world unchanged.
- **Fingerprints.** Adding the applied pool alone changed the headless fingerprint, because it hashes
  every pool's type and count; with the pool left unregistered the world reproduced `C7216D808D8BF25F`
  exactly, so the step changed nothing else. With the pool: `C2C11D769611C48C`. After the crawler
  change (its own allocator sequence): `67F682054CEECEA2`.

Measured (Release, seed 1, 3072², frames 600-3600) against a baseline saved immediately before: frame A/B
`EcsContext.Update` 1.448 -> 1.439 ms/frame (-0.6%), nothing flagged; memory: `CrawlerComponent` holders
13,063 -> 1,451, pools 174.3 -> 171.9 MB, allocation before the range 1,478.8 -> 1,475.3 MB, collections
30/18/6 -> 28/17/5.

### Crawler number selection

- **A seeded permutation, not rejection sampling.** `UniqueNumberAllocator` runs a counter through a
  balanced 4-round Feistel network keyed from the seed (SplitMix64). Each allocation is O(1), nothing is
  stored beyond the counter, and no number repeats. The old version drew random numbers against a
  `HashSet` of every number issued: slower as the range filled, unbounded memory, and no exit once full.
- **The range is 1 to 2^24 (16,777,216),** rounded up from the source material's 13,000,000 so the
  permutation covers it exactly and needs no cycle-walking. `valueBits` must be even (balanced halves).
- **Running out.** `TryAllocate` returns false once every number is issued. From then on the factory
  spawns a Crawler request without `SpawnFlags.Crawler`, and a skeleton flagged as a crawler before that
  has the flag cleared when it is built (`AssignCrawlerNumber`) and becomes a plain NPC. Crawlers already
  numbered keep theirs. The flag is cleared lazily at build rather than by a sweep at exhaustion: nothing
  else reads it on an unbuilt entity.
- **Save/load** will need to persist the counter alongside the seed; nothing restores it yet.
- The same session seed now gives different crawler numbers than before this change.

### Loot boxes

A loot box is an untradeable inventory item that, when activated, opens every box the player holds and
grants their contents straight into the inventory. Module: `Game/Modules/Lootboxes/` (`LootboxModule`,
requires `BlueprintsModule`; `AchievementModule` requires it). Replaced the old `Lootbox` placeholder
record in Achievements.

**Types, rarities and item definitions**
- `LootboxTypeDefinition` (Id, Name, optional sprite/glyph) registers into `LootboxCatalog`
  (`GameModuleContext.Lootboxes`), so a mod adds or replaces a type by Id. Built-in types
  (`LootboxTypes`): Adventurer, Alchemist, Exorcist, Investor, Librarian, Weapon, Boss, Quest, Viewer Gift,
  Sponsor Gift. `ItemRarity` (Bronze..Celestial) is `Game.Modules.Rarity`'s, shared by items and loot boxes; ordinal
  order is the rarity order.
- **Item definitions are created on demand**, never up front: there will be dozens of types and most
  (type, rarity) pairs will never be granted. `LootboxCatalog.GetOrCreateItem(LootboxKind)` builds the
  pair's `ItemDefinition` on first grant and registers it into `ItemCatalog`. Its Id is a SHA-256
  name-based Guid of (TypeId, Rarity) (`ItemIdFor`), the same in every session and save.
- `ItemCatalog.TryGet` (`LoadingCatalog`, Engine) falls back to
  its definition sources (`ICatalogDefinitionSource<T>`): `LootboxCatalog.TryResolve` recognizes any pair's id (it indexes every
  registered type x 6 rarities, ids only, re-indexed when types were added) and creates the definition.
  Only a loaded save needs this today; it keeps the id scheme save-safe.
- A box's definition: "{Rarity} {Type} Box", `[Tag.Lootbox]` (the inventory tab), `CanTrade: false`,
  `GoldValue` 0, the placeholder contents, the type's one sprite
  (`LootboxTypeDefinition.ShownSpriteId`; the default is `BuiltInSpriteIds.Lootbox`), its `Rarity`, the type's glyph and glyph color (default gold, the
  same for every rarity), and no `Activator`.
- **Rarity is a frame around the icon** (2026-12-22, replacing a chest per rarity): `ItemDefinition.Rarity`, set by
  `LootboxCatalog` and by nothing else yet (it isn't a field of the Items table), and Presentation's
  `RarityFrameRenderer` draws that rarity's frame (`PresentationSpriteIds.RarityFrames`) with the icon inside it: grid
  cells, cards, the drag ghost, Item Details and its popup, the results window. Item rarities will use the same frames.
  A frame whose sheet is missing is an outline in the rarity's colour (`RarityChrome.ColorOf`, also the results
  headers' text). The six frames are one sheet of ours, `Spritesheets/rarity-frames`: Stone Crypt LITE has four frames
  for our six rarities, so its epic frame is recoloured to each rarity's colour.
- Same type and rarity stack through plain `InventoryActions.AddItem`.

**Contents, and overriding them per box**
- `IItemContents.Roll(SeededRandom, ItemCatalog)` lives in Inventory, beside `ItemDefinition.Contents`:
  "an item that grants items when opened" isn't loot-box-specific. Implementations compare by value.
- `RandomSingleStackContents` is the placeholder every box uses: one stack of 1-10 of one item picked
  uniformly (candidates sorted by Id) from every tradeable item that isn't itself opened. Type and rarity
  don't affect it -- TODO.md's "Lootbox drop tables" replaces it.
- `SetItemContents` is fixed rewards; equal when its entries are equal in order.
- `LootboxReward(TypeId, Rarity, Contents?)` is what every award declares. A reward with `Contents`
  is granted as a per-stack `Override` of its kind's definition (`AddItemWithOverride`), cached per
  (kind, contents) so every grant shares one definition. It keeps the kind's id, name, sprite and tab,
  stacks only with boxes carrying equal contents, and never stacks with the usual box of its kind.
  Opening reads each stack's effective definition, so overridden boxes need no special path.
- Side fix: plain `AddItem` now only merges into a stack with no `Override` (it used to merge into an
  overridden stack of the same item id). `AreEquivalentOverrides` compares `Contents` and `CanTrade` too.

**Untradeable items and the hotbar**
- `ItemDefinition.CanTrade` (default true), not the tag, is the "can't be traded, looted, sold, bought,
  dropped or destroyed" rule, so a future quest item can reuse it. Named to match `CanBindToHotbar`.
- `InventoryActions.MoveUnits` takes the `ItemCatalog` and refuses
  an untradeable stack with no state changed -- the one check behind give, take, corpse looting, shop
  buy/sell, trade staging and plain drag-drop. An item the catalog doesn't know carries no restriction.
  To pass the catalog, `UiInputController`'s `ItemCatalog` became required (it was optional for tests)
  and the shop/trade drag-drop resolvers lost their no-catalog branches.
- `ShopActions.CanTrade` is false for an untradeable item, so shop and trade UI grey it out. The item
  context menu offers no Give/Take/Sell/Buy/Add to trade for it.
- Not hotbar-bindable is separate from `CanTrade` (an untradeable quest item may still be usable):
  `ItemHotkeyBindingQueries.CanBind` is false for `Tag.Lootbox`, read by the cell's `CanBindToHotbar`
  and `HotbarContent.BindItem`.
- A cell that can neither be traded nor bound never starts a drag -- no drop could send it anywhere.

**Granting and sources**
- `LootboxActions.Grant` is the one grant path; it publishes `LootboxGrantedEvent`. Admin Mode's map
  context menu has "Grant loot box >" (type, then rarity) on any entity -- a permanent test tool.
- **Achievements** (`IAchievementDefinition.Lootbox`): unlocking records an
  `UnclaimedAchievementLootboxComponent` (achievement id + reward as declared) -- game state, not UI.
  The box is granted only when the player closes that notification for good:
  `NotificationCenter` publishes `AchievementNotificationDismissedEvent` (immediate, not buffered -- the
  simulation doesn't drain while paused or in menu mode) for Close, "Close" and "Close All", never for
  minimize (the Closed handler tells them apart because minimizing re-queues the notification as unread
  first). `AchievementModule` subscribes and claims for the player; `AchievementLootboxClaims.TryClaim`
  removes the record then grants, so it can't grant twice.
  A minimized or never-opened notification never pays out -- no timeout, no fallback.
  Boxes: AngelInvestor Bronze Investor, Scammed Bronze Investor, Archivist Bronze Librarian, DrinkingProblem Bronze Alchemist
  (set contents: 2 Health Potions, 2 Cure Poison Potions), EarlyAdopter Silver Adventurer, EmptyPockets
  Bronze Adventurer, InertGas Bronze Exorcist, SpellCaster Bronze Adventurer (set contents: 5 Mana
  Potions), UnarmedCombat Bronze Weapon. `RewardText` explains only an unusual reward, why a particular
  one was given, or why none was; the popup omits the Reward line when it's blank, so an achievement
  that just grants its box has none.
- **Bosses**: `BlueprintDefinition.Lootbox` is a facet, resolved like the others (the last part in
  build order to declare one wins; `ResolvedBlueprint.Lootbox`). The `Boss` trait declares Bronze Boss,
  so the Goblin Foreman and anything Boss is applied to pay out. `BossLootboxAwarder` (subscribed to
  `EntityDiedEvent` in `LootboxModule.RegisterBehavior`) grants the box when the killing blow's source is
  the player: the most recently applied part with a box wins, else the spawn blueprint's. It reads
  definitions, never components, so a boss that died unbuilt still pays out. One box per death, player
  killing blow only -- confirmed as intended. Kill credit for a status-effect tick goes to whoever
  started that run of the status (poison and burning keep their first applier's source); left as-is.
  Credit by contribution is TODO.md's "Advanced boss loot box awards".
- Quests, viewer gifts and sponsor gifts don't exist yet; their types do, and each will call
  `LootboxActions.Grant` with a `LootboxReward` on its own award declaration.

**Opening**
- "Open All" (the context menu's only option on a box) or double-clicking any box opens
  every box the player holds. Never blocked: no action lock and no location check (safe rooms are a TODO).
- **A direct call, not a System.** `ItemActivationSystem` is a system because consumables need the
  action lock, map targeting, system ordering and the skeleton guard; opening needs none of that and only
  touches the player's own built inventory, which Presentation already mutates between frames. A system
  would poll an empty queue every frame.
- `LootboxOpener` (`GameModuleContext.LootboxOpener`, handed to Presentation through
  `GameBootstrapResult`/`WorldSessionContext`) groups the boxes by kind -- every stack of one kind, split
  or overridden, is one group -- orders groups by rarity then type name (ordinal), and for each unit
  consumes it, rolls its effective contents and grants the rewards. It returns `OpenedLootboxGroup`s:
  kind, count, and items combined by id (`GrantedItem`: id, summed quantity, the stack the last one
  landed in). It draws from its own `SeededRandom` (runtime spawn seed xor a salt), so opening shifts no
  other roll and seeded runs reproduce.
- Rewards go through `ItemGrants.Grant`, which bakes a wand's charges from the recipient's Intelligence
  (`WandGrantEffects.Grant`) and adds anything else plainly; `AddItemWithOverride` and
  `WandGrantEffects.Grant` now return the stack they granted into. `PlayerKit`'s wand grant uses it;
  `TreasureChest` deliberately doesn't (its wands would bake from the chest's absent Intelligence).
- Rewards are always items. A non-item reward is authored as a one-time consumable whose effects do it.

**Results window** (`Presentation/UI/Lootboxes/`)
- `LootboxResultsWindowController.Show` opens one "Loot Boxes" window beside the player's Inventory
  window (a menu window: pauses, Escape closes), replacing its contents if already open. Sized from
  `LootboxChrome` (8 columns at open, up to 75% of the map's height; beyond that it scrolls).
- `LootboxResultsContent` (an `IElementContent`) lays out one section per group: a header in the rarity
  color, "Bronze Adventurer Box" or "... x3" when more than one box of that kind opened, then the
  group's combined rewards as `InventoryItemStackCell`s showing what the group granted. Re-flows on
  resize with the same reentrancy guard as `InventoryGridContent`.
- Reward cells set the new `IsDragSource = false` (reset true by every `Configure`), so they never
  start a drag and offer no context menu. Hover shows the inventory's tooltip (the summary text is now
  shared as `ItemHoverSummary`).
- Click opens Item Details at the cursor, as wide as the results window: `ItemDetailsWindowController.Open` takes
  an optional width-source window, and a reward whose stack has since been used up opens read-only through
  `OpenDefinition` (stack id `ItemDetailsWindow.NoStackInstanceId`; Compare does nothing).
  The results window counts as inside Item Details on its own (it joins the item windows' `ElementGroup` while open), never through another window.

### Map areas, fixed placements and the Workshop Map tab (2026-10-22)

Child 6 of `EPIC-sprites-ui-engine-and-dev-tools.md`, all four phases: the area format, the starting area at a fixed
placement, the read-only Map tab, and its neighborhood preview, with a new performance baseline. Code: `Game/Areas`,
`Engine.Content.ContentDocument`, `Game/TestMapBuilder.cs`, `DungeonCrawlerWorld/Workshop/Builders/MapAreas`.
Follow-ups are TODO.md items: "Workshop: edit map areas" (Engine, High), "Area pools", "Nested areas", "Area entry
points", "Areas that follow the player" (Game, Medium); mods' area files are `PLAN-data-driven-actions-and-items.md`
Phase 6.

**What the research settled** (Tiled, LDtk, DCSS vaults, CDDA JSON mapgen, Caves of Qud, Godot/Unity/Unreal, Spelunky,
Brogue)
- Text first, editor later: rows of symbols plus a legend (DCSS, CDDA), which a person or Claude writes and a diff
  shows. Editor-first formats (Tiled's base64 layers, LDtk arrays) are unreadable by hand.
- Cells mean things: a legend entry names a terrain key and blueprint Guids, never a position in a list.
- Entities are placements of blueprints with a stable id per placement (LDtk's IID), never copies.
- Selection is filter -> chance -> weight and placement is a rule (DCSS, CDDA) -- that half is "Area pools".
- Uniqueness is declared, on a placement now (one living at a time, with a fallback, DCSS's `KMONS`).
- Authored and generated are one pipeline (Qud): an area is stamped into a neighborhood's plan between the generated
  layout and the population, on the worker, as data.

**The format**
- `AreaDefinition`: Id, Name, Description, Tags (`Area.*`, declared in `GameTags`), Width, Height, `Layers` (rows per
  `MapLayer`, keyed by the layer's name; Ground required, a missing layer keeps what generation made), `Legend`
  (`AreaCell`s), `Palettes` (Guids), `Entities` (`AreaEntityPlacement`) and `Markers` (`AreaMarker`).
- **Space keeps everything generation made; every other symbol must be defined**, and a part a legend entry leaves out
  (floor, wall, spawns) keeps too. Symbols are printable ASCII other than space, `"` and `\`, so file columns stay exact.
- `AreaCell`: `Terrain` (a floor key; refused on Flying, which has no floor), `Structure` (a wall key; refused on Flying too) or
  `ClearsStructure`, and `Spawns` (`AreaSpawn`: one blueprint or a weighted `OneOf`, optional size, `Chance`). The
  legend is a list of entries with an `"s"` symbol, not an object keyed by symbol, so every key is schema-checked.
- `AreaEntityPlacement`: `PlacementId`, X/Y (the footprint's top-left, as a `SpawnRequest`'s), Layer, Blueprint,
  optional Size (null = the blueprint's own; kept as X/Y/Size rather than a Rectangle, so the default follows the
  blueprint), Chance, `Unique` + `Fallback`, Description (authoring notes).
- `AreaPalette` (Id, Name, Legend): later palettes override earlier, the area's own legend overrides all
  (`AreaLegend.Resolve`). `AreaPlacement` (fixed): area Guid, neighborhood cell, offset in it.
- No area rules yet (a boss room refusing teleports, a safe room): whether they are hard-coded by tag or authored is
  undecided, and the format reserves nothing for them. The one behaviour an area has is that random population and
  shrines stay out of every cell it defines.

**Storage**
- One area per file, `Master/Areas/*.json`, through `ContentDocument`: one indented object with the format and table
  first, a list one element per line and anything inside a list compact on its line, so rows are one per line and a
  placement is one line. It is still one record through a codec with an enforced schema (`off`/`rep` apply). Reading
  keeps every value's line and column by path (`ContentSourceMap`), which is how a failure names a row's column.
- Palettes and fixed placements are JSON Lines tables (`AreaPalettes.jsonl`, `AreaPlacements.jsonl`). Visual Studio's
  JSON editor warns on any `.jsonl` file ("Only one top-level item"); the format stays, and each developer maps
  `jsonl` to the text editor (Tools > Options > Text Editor > File Extension).
- `AreasModule` (Requires Terrain) fills `GameModuleContext.Areas` (`AreaCatalog`) with each record's
  `ContentRecordLocation`. Area files are copied to every output by `Content.csproj`, and root
  `Directory.Build.targets` deletes area files in an output the build no longer ships -- a copy never removes one.

**Checks** -- `AreaContentValidation`, after every `Configure`: rows fit Width/Height; every symbol defined; keys and
Guids exist and blueprints are spawnable; no floor or wall on Flying; footprints inside the area, blocking ones not
overlapping each other or a wall; placement and marker ids unique; tags declared; fixed placements fit their
neighborhood and don't overlap; exactly one `PlayerSpawn` across the placed areas. Failures are `ContentFailure`s
(file, line, column, record). The game throws on any; a build made with `collectsContentFailures` (the Workshop's)
leaves the failing records out, checks again until nothing more fails, and lists them.

**Instances and stamping**
- Every stamp is an `AreaInstance`: its own key (for a fixed placement, the placement's Guid), definition, seed and
  world origin. Generation and the Workshop stamp instances, never a definition, so an area that follows the player
  reuses the format and stamp unchanged.
- **Residents are part of the place**: a fixed placement's instance seed is the neighborhood's layout seed mixed with
  the placement's Guid (`AreaSeeds`), and each resident rolls Chance, OneOf and its seed from its own sequence (by
  placement id or cell), so they are the same on every visit and one never shifts another.
- `AreaStamp.Apply` is pure and worker-safe; legends are resolved to ids once per definition. Explicit placements
  are planned first, then symbol spawns row by row.
- `TestMapBuilder.Plan`: generated layout -> fixed placements stamped -> aura rows -> shrines and population skipping
  covered cells (per layer) -> the areas' spawns as their own batch after the shrines and before the creatures.
- **Uniques (confirmed):** a named blueprint placed `Unique`; one alive per session, never back once killed this
  session, else its fallback. Decided only when the spawn happens, on the main thread (`AreaSpawner` +
  `UniqueEntityRoster`, told of deaths and destructions by the build) -- no snapshot taken while planning. A unique's
  seed comes from the area and placement alone, so it is the same individual anywhere. Names come from blueprints
  only. No starting fixture is Unique (a killed Foreman would never come back).

**The starting area** -- `Areas/starting-area.json`, 32x32 at neighborhood (0,0)'s origin, tagged `Area.Testing`,
TEMPORARY until a pool of starting areas replaces it. The hallway cross clipped to the box, Holy Ground at (14,13),
the 13 fixtures as explicit placements with their old comments, the `PlayerSpawn` marker at (17,13), which
`FloorBuilder.PlayerSpawnOrigin(areas)` reads. All three layers are defined (`,` from the Core palette keeps
generated terrain), so no random creature spawns in the box on any layer; the rest of the neighborhood is generated.
The seeded world changed once (shorter arms, an empty box, fixtures' new seeds).

**The Map tab (read-only)**
- Browser sections: Placed areas, Unplaced areas, Palettes, Placements. The preview (720 wide) and details titles
  name the kind selected; the details pane is the third column, with Cell Details (the hover readout) under it, and
  Related the fourth. `RecordBrowserTab` gained the optional details pane, per-record titles, and columns placed
  from each window's actual right edge.
- **Previews are real builds** (`AreaPreviewBuild`): a session over a bounded map the area's size, a plain fill under
  the area, the game's `AreaStamp`, factory and `MapRenderer` (`AreaMapView`: layer, zoom, pan, grid, hatched
  transparent cells, markers, hover). Reroll changes only the preview instance's seed. Nothing is
  simulated, and a spawned entity's aura normally enters the field on the next frame, so both previews call
  `AuraField.PlaceEntitySources` once everything is spawned: torches light them and shrines glow.
- **Neighborhood preview**, in a placement's preview: a world seed, the starting window as a 3x3 grid of cells and
  8 arrows around the map. `FloorBuilder.StartingNeighborhoodRecords(seed, floorNumber)` gives the records a session seeded the
  same way assigns. Seeds are derived per coordinate (see "Deterministic world generation"), so any cell could be
  previewed exactly; the preview still offers only the 9 starting-window cells. Built on a worker with a spinner (builds share nothing, so they
  may run beside the UI); the two most recent are kept. Placement Details shows the spawn count.
- The map is as tall as the window's maximum height allows: a WrapContent window ignores its maximum size, so the
  preview builds, measures, and rebuilds with the map shrunk by its overflow.

**Fixed underneath it** -- a press no longer reorders a child in a Horizontal/Vertical parent (`Element.RaiseToFront`;
it moved a clicked list row to the bottom at the next arrange); the Workshop tab strip and browser take a new maximum
size on resize; `NumericField.CommitTypedText` for an owner that reads Value on a press that doesn't move focus;
`MapRenderer` is disposable (its render targets were never released); `Catalog<T>.Remove` (redirects untouched).

**Baseline** (2026-10-22, Release, seed 1, frames 600-3600, map 3072): headless A/B against `pre-build-pipeline`
-4.8% `EcsContext.Update` (5.84 -> 5.56 ms/frame), no regressions, a different world by design; pools +0.2 MB, live
heap -0.3 MB. Saved as `baseline-build-{release,debug}` and `...-map-areas`.

### Deterministic world generation

(`PLAN-deterministic-world-generation.md`, landed 2026-10-27.) A seeded session generates the same world whatever the
player does. Before, a neighborhood's seed was the next value of the session's one `MathUtility` when its coordinate
was first needed, and combat, NPC behaviour, burning, poison and body-part picks drew from the same sequence -- so
fighting one extra goblin changed every neighborhood reached afterwards.
- **Derive, don't draw.** `Engine.Math.SeedMix` (SplitMix64's finalizer, FNV-1a for names, a Guid fold, `Pack` for a
  pair) is the one mixer; `AreaSeeds` delegates to it. A layout seed is `NeighborhoodSeeds.ForLayout(session seed,
  floor, cell X, cell Y)`; a population seed `ForPopulation(layout seed, visit index)`. The player's and the test
  dummy's spawn seeds are mixed from the session seed with a salt each. `EntityBuilder.Apply` mixes the applied
  blueprint's Guid with `SeedMix.Of(Guid)`, not `GetHashCode`.
- **One stream per purpose.** `Engine.Math.RandomStreams` (`GameModuleContext.RandomStreams`) hands out a `MathUtility`
  per `RandomStreamKey(owner module Id, name)`, seeded from the session seed and the key. Keys live beside what they
  seed: `EffectServices.RandomStream` (Core: every effect entry, body-part picks included), `BurningModule` and
  `PoisonModule.TickRandomStream`, `NpcBehaviorModule.BehaviorRandomStream`, and for sequences kept elsewhere
  `EntityFactory.RuntimeSeedStream`/`CrawlerNumberStream` and `LootboxOpener.RandomStream`. Builds take an
  `int sessionSeed` (0 for the trial, staging, Workshop and exporter builds); nothing holds a shared sequence.
- **Guards.** `WorldGenerationIndependenceTests` plans a strip of three neighborhoods in two sessions on one seed,
  one after thousands of rolls on every gameplay stream and runtime spawns, in reverse order, and compares layouts,
  spawn lists and area instances; and the same coordinate on another floor differs.
  `WorldGenerationRandomnessArchitectureTests` keeps `RandomStreams`, `MathUtility`, `Random` and `GameModuleContext`
  out of `NeighborhoodRecords`, `NeighborhoodRecord`, `TestMapBuilder` and `AreaStamp`.

Decisions (don't re-litigate):
1. Population keeps the visit index: a return brings new creatures, and two runs that populate a coordinate as many
   times get the same ones. A reload from the streamer's cache isn't a visit.
2. Streams are keyed by owner Guid + name (a mod's never shift a built-in's; a replacement takes over its stream),
   not a fixed enum of purposes.
3. One Effects stream for every effect entry, not one per entry type.
4. `CellSeeds` keeps its own 32-bit mixer: the terrain image's per-cell hot path, already pure.
5. `MathUtility` keeps both its static clamps and the instance roll wrapper.
6. Real map generation: a neighborhood's choices may read its neighbours' derived values, never which neighbour was
   decided first (TODO "Real map generation").

Seeded worlds changed once (Phase 1: layouts and populations; Phase 2: crawler numbers, loot box rolls, every
gameplay roll), and so did the headless fingerprint.

**Baseline** (2026-10-27, Release, headless, seed 1, frames 600-3600, map 3072): `EcsContext.Update` 1.56 ms/frame
(5 runs, one world, fingerprint `AE2E5D7BDDC0CE36`), worst frame 8.8-16.4 ms. Saved as
`baseline-build-release-deterministic-generation` and `Log/phase-benchmarks/20261027-233439.json`. Runs on earlier
builds play a different world and aren't comparable row for row.

### Performance cleanup and the 60 fps limit (2026-12-24)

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

### Staged compilation (2026-12-24)

GameShell runs with .NET's tiered compilation on (`TieredCompilation` in `GameShell.csproj`): a method is compiled quickly at
its first call, and again, fully optimised, on a background thread once it is called often. With it off, every method is
compiled fully optimised at its first call, on the thread that called it, and never again.

**Measured** (Release, seed 1, map 3072; off is the baseline `post-drift-cleanup`, on is the same code with the setting
changed; medians, one world).

| | Off | On |
|---|---|---|
| Headless, frames 600-3600, average (5 runs) | 1.284 | 1.159 (-10%) |
| Headless, frames 600-3600, worst | 8.5 | 4.9 |
| Headless, frames 9000-12000, average (2 runs) | 1.156 | 0.905 (-22%) |
| Headless, frames 1-599, total | 1123 | 2110 |
| Windowed, frames 600-1500, average of the whole frame (3 runs) | 2.15 | 1.82 (-15%) |
| Windowed, frames 600-1500, worst simulation / draw | 8.5 / 0.7 | 4.2 / 6.9 |
| Windowed, frames 1-600, average of the whole frame (3 runs) | 3.63 | 3.51 |
| Windowed, frames 1-600, worst simulation / draw | 239 / 135 | 160 / 71 |

All in ms. The cost is the first frames run headless, which take twice as long because they run on the quickly compiled code;
windowed, at 60 fps, they don't. One draw of 6-7 ms appears in frames 600-1500, within the budget; its cause wasn't traced.

**Compiling ahead of time was tried and not kept** (ReadyToRun over the six engine and game assemblies). Alone it is slower
for the whole session: 1.46 against 1.18 with neither, frames 600-3600, and still 1.46 against 1.13 by frame 9000. Together
with tiered compilation it starts best (first frame 100 ms against 159) but is slower than tiered compilation alone headless
(1.48 against 1.06, then 0.98 against 0.90 once settled) and no faster windowed. Its best form also needs crossgen2's
`--inputbubble` with reference assemblies, which its own help calls unsupported.

**Comparing builds:** a build from before this setting differs by it alone, so a change is measured against a baseline saved
since.

### Performance pass (2026-10-29)

TODO "Resolve highest performance costs". Every number is headless Release, seed 1, frames 600-3600, map 3072.

**Profiling here.** `dotnet-trace` (installed globally) offers only `dotnet-sampled-thread-time` on Windows (~100 Hz).
It suspends threads at GC safe points, so self time lands on the next safe point: it put 80% of `AuraSystem` on
`EventBus.Publish`, which costs ~0.1 µs a call. Use it for which branch is expensive, never for which method. `wpr`
(kernel sampling, unbiased) needs an elevated prompt. Exact splits came from temporary probes: a static Stopwatch
accumulator gated to the benchmark range from `SystemManager.Update`, printed at exit. Probes inflate totals (~2.7x
here), so read proportions and per-call costs only. `JitInfo.GetCompilationTime(true)` around a call tells a JIT stall
from real work.

**The worst frame is JIT, not a rescan.** Frame 727's 6.5-16 ms is the first aura source ever removed (a Healing
shrine, size 4, 41 cells, 3 occupants): 7.6 ms of `DeathSystem`'s 7.8 is the JIT compiling 14 methods. Every later
removal costs 3-45 µs. GameShell had `TieredCompilation` off then, so a method's
first call compiled it fully optimised (now on: "Staged compilation").

**TestCombatBehaviorSystem.** Its cost is the Neighborhood tier (visited every 120 frames): ~560 decisions a frame,
91% ending in a wander. Each read the 8 tiles around the NPC for an enemy, then the same 3x3 again for a corpse --
13.8 M tile reads in the range, 96.5% of them empty, ~72 ns each (the per-cell occupant index is 12 MB a
neighborhood, so nearly every read missed cache). Two changes, same world fingerprint, `TestCombatBehaviorSystem`
0.503 -> 0.403 ms/frame (-20%), `EcsContext.Update` 1.300 -> 1.186 (-8.8%):
- `Map.TryGetOccupantList` finds the neighborhood once rather than twice, and tests the column's layer mask (a byte a
  column) before the per-cell index, so an empty cell is answered from a twelfth of the memory. Alone: -7.4% on the
  system, and every occupant reader shares it.
- `TestCombatBehaviorSystem.HasOtherOccupantOnOrBeside` passes once over the footprint and the ring around it -- every
  tile a melee target or a lootable corpse can be on. Nobody else there and both branches are skipped unread. Neither
  writes or rolls before finding an occupant, so nothing a decision does changes.

**AuraSystem's ticks.** ~350 exposure ticks a frame (1.06 M in the range; lava's burn 970 k of them). Per tick, before
the change below: the wheel finding and validating the instance ~160 ns, the dead/transform/catalog checks ~105,
`GetTotalPowerAt` ~205, `TryFindStrongest` ~20 for an aura with no entity sources and ~865 for one with them (Healing:
9,509 shrines, 5% of ticks), the effects ~350, the re-arm ~60 plus ~30 replaying it as a deferred schedule. The effects'
share is a few pool reads per step (body part, stack scaling, current stacks, applying, the event), and
`StatModifierMath.GetEffectiveValue` is already one page read for an entity with no modifiers. The benchmark's own
per-event timing adds ~0.1 µs to every published event, so event-heavy paths read a little worse under
`--benchmark-frames` than in play.

The field's two lookups were chains of dependent reads through hash tables, and ticks read cells in no spatial order,
so every one missed the last-found cache. Same world fingerprint, `AuraSystem` 0.292 -> 0.262 ms/frame (-10.5%),
`EcsContext.Update` 1.185 -> 1.148:
- `AuraTotals`: an aura's neighborhoods are a short list searched in order (it holds only the dozen or so around the
  window) instead of a tuple-keyed dictionary, and a chunk slot holds its `int[]` directly, the non-zero counts in an
  array beside the slots -- one read fewer per cell.
- `AuraSourceIndex`: a chunk's bucket is an array slot in its neighborhood's grid (the same list search finds the
  neighborhood) instead of a dictionary keyed by (chunk X, chunk Y, layer), so each of the up to nine chunks a query
  reads is an index, not a hash. This is the path every entity-sourced aura's tick takes.

Further aura work is on hold until more auras exist (TODO): today's seed is almost all static lava, which can't show
which of the remaining options pays.

**MovementSystem.** ~650 visits a frame, nearly all Neighborhood tier: 43% waiting out a retry backoff (~66 ns), 9%
dead, 8% with nowhere to go, 39% stepping (~257 a frame, every one cardinal, ~900 ns each). Of a step: the map indexes
400 ns (leaving the old cell 236), the lock frames 163, the destination re-check 137 (kept: other entities step between
the decision and the move), `IsBlocking` 60, the transform, lock and frame-buffer writes ~130. Two changes, same world
fingerprint, `MovementSystem` 0.164 -> 0.151 ms/frame (-7.9%, 5 runs a side, spread 4.2%) -- less than the probes
predicted, since they inflate small steps:
- `Map.TryMoveSoleOccupant`: a 1x1 entity alone in its cell stepping into an empty one in the same neighborhood hands
  its occupant list to the new cell and moves its Blocking slot and layer bits -- exactly the state a remove then an
  add leaves (the slot the remove frees is the one the add pops). `World.MoveEntityUnchecked` tries it first;
  anything else takes the remove-and-add path.
- `StandardActionLockFrames.ResolveMovementForEntity` (gone since 2026-12-23, when a step got a length of its own): a
  step's lock read ActionLockFrames and MovementLockFrames in one walk of the modifier chain (`StatModifierMath.GetSums` for two targets, `StatModifierSums`) instead of two.
  Summed in chain order with only unconditional modifiers, so every result is the same float as before.

**BurningSystem and the Ghosts.** 926 k burn ticks in the range, 778 k (84%) on Ghosts -- the test-fixture race with
no health, 2% of the UnderGround layer, which is a dirt and lava mix, so ~20 k of them stood in lava. Each tick there
damaged nothing (~90 ns) and re-armed (~55 ns), and the lava aura's next tick topped the burn back up to 20, so it
never ended: ~18.9 k timers alive throughout, and most of `AuraSystem`'s ticks were the same Ghosts. The real burns:
~143 k simple-health ticks (~540 ns: incoming damage ~105, the health write with its maximum-health walk ~115, the
damage ledger ~85, death, floating text and player checks ~45), ~184 k body-part ticks (~400 ns), ~40 k on corpses.
`PoisonSystem` is the same shape and cost per tick (~605 ns simple health), except a body-part creature (~870 ns,
through the general complex-health path). Ghosts are now permanently immune to Burning and Poison (granted in their
build, as the shrine and chest do): `BurningSystem` 0.084 -> 0.023 ms/frame (-72.5%), `StatusEffectAppliedEvent`
-73%, but `AuraSystem` +10.6% -- a refused grant is the dearer path (TODO). The world changed: fingerprint
`EA01C26D6323B7D0` from here on.

**A refusal is decided once.** A refused grant used to check immunity up to three times: the applier's own check
(`StatusEffectImmunity.IsImmune`, inside `BurningEffects`/`PoisonEffects`/`ParalysisEffects.ApplyStacks` and
`BurningApplier`'s body-part path), then `StatusEffectGrantFloatingText` again for "Immune" when the target is
near the player, then `StatusEffectGrant` again to choose Refused over NoEffect. `IStatusEffectApplier.ApplyStacks`
(and its `StatusEffectStackApplication` delegate) now returns `StatusEffectStacksApplied` -- the stacks landed and
whether an immunity refused them -- and both readers use that. Zero stacks for any other reason (the cap, a
refreshed non-stacking effect) is still NoEffect, so every outcome is as before: same fingerprint
(`EA01C26D6323B7D0`). A landed grant does the same work as before. The A/B was too noisy to read (spread 36%);
on the arithmetic it saves one immunity lookup per refused tick, ~0.02-0.03 ms/frame here.

**A refusal is the cheap path.** `StatusEffectGrant` checks immunity first, before it resolves a body part, scales
the stacks through both modifier ends or reads the current stacks, and stops there: it publishes the same blocked
event and "Immune" text the applier did and returns Refused. A grant that goes ahead passes
`immunityAlreadyChecked: true` (`IStatusEffectApplier.ApplyStacks`, the `StatusEffectStackApplication` delegate,
`BurningEffects`/`PoisonEffects.ApplyStacks`, `ParalysisEffects.Apply`, `BurningApplier`'s body-part path), so a landed
grant still checks immunity exactly once; direct callers of the stack functions (potion abuse, `FloorBuilder`, tests)
keep their own check. Two deliberate differences: a target that already holds every stack it could and then becomes
immune is Refused rather than NoEffect (`StatusEffectGrant_ImmuneTargetAlreadyHoldingTheStacks_IsRefusedNotNoEffect`),
and a refused `Random`-part grant no longer rolls a part from the Effects stream. Same world fingerprint here (the
refused targets, Ghosts, have no parts to roll). Against the build before the Ghost immunity, `AuraSystem` reads +2.1%
(was +10.6% with the immunity alone, +5.8% after deciding the refusal once; spread ~9%) with `BurningSystem` -71.5%.

**The immunity pool is held, not fetched.** `EffectServices.StatusEffectImmunities` holds the immunity pool, and
`StatusEffectImmunity.IsImmune`/`HasImmunity` take it directly (the `ComponentManager` overloads stay, for callers
outside effects), so a grant's immunity check is no longer a dictionary lookup by type; `StatusEffectImmunityGrant`
uses the same pool. That makes StatusEffects one of `EffectServices.RequiredModuleIds` -- every built-in module that
applies effects already had it (`BuiltInModulesTests` passed unchanged). Quiet machine (spread 1.1%), against the
build before the Ghost immunity: `AuraSystem` -3.4% (0.270 -> 0.261), `EcsContext.Update` -7.1% (1.168 -> 1.085),
same world (`EA01C26D6323B7D0`). The Ghost immunity's +10.6% on `AuraSystem` is gone and then some.

### Occupied-cell scans (2026-11-24)

`PLAN-occupied-cell-scan.md`. A rectangle of occupants on one MapLayer is read with
`IOccupiedCellQuery.GetOccupiedCellsIn` (`World`, over `Map`; `GameModuleContext.OccupiedCells`), a `foreach` over an
`OccupiedCellScan` that allocates nothing. It reads the column masks the map already keeps
(`MapNeighborhood.OccupiedLayerMaskByColumn`, a byte a column, bit N set exactly when MapLayer N's cell has an occupant):
one neighborhood lookup per row segment, a byte test per tile, and an occupant span built only for a cell whose bit is
set. No data was added and no write changed.

Its rules:
- **Order is fixed: Y ascending, then X ascending.** Every caller gets this one order, so a tie is decided the same way
  on every run.
- **It reads the cells the per-tile loop would**: negative coordinates, a row crossing a neighborhood border, an
  unloaded neighborhood (skipped), a neighborhood a bounded map cuts short, a layer off the map (empty).
  `OccupiedCellScanTests` holds it equal to the per-tile loop across all of them.
- **It reads only.** It writes no cache, so a worker could use it. A cell's `Occupants` span follows
  `GetOccupantEntityIdSpanAt`'s rule, and nothing may change occupants while a scan is open: a caller whose work can
  (`ProcessingTierSystem`, where a tier change can build a creature) collects the occupants first and acts after.
- It is its own interface, so `IMapQuery`'s test doubles don't have to fake it. A test double that needs it backs its
  occupants with a small real `Map`, loading only the neighborhoods the test uses.

Where it is used, each timed in Release against the per-tile loop it replaced:
- **NPC perception** (`NpcDecisionContext`'s hostile adjacency, hostiles in sight and allies; `NpcLooting.TryFind`,
  which `LootNearby` asks with no "anyone near" gate first: an empty rectangle costs a mask read a row either way). Hostile adjacency is one rectangle a tile beyond the footprint, leaving out occupied cells
  inside it, so a Tiny or Phasing hostile sharing the footprint isn't adjacent. `NpcDecisionSystem` 0.538 -> 0.496
  ms/frame (-7.8%, 7 runs a side, spread 3.2%), `EcsContext.Update` -4%, same world.
- **The streamer's border scan** (`NeighborhoodStreamer.RestoreStraddlingFootprints`): four strips a layer. 135 -> 62
  µs a load.
- **Tier updates** (`ProcessingTierSystem.RetierRectangle`). Per reference move: a straight step 5.5 -> 3.6 µs, a
  diagonal 10-12 -> 4.5, a MapLayer change 706-752 -> 133-154, a neighborhood crossing 5.8 -> 3.0. Retiering now goes Y
  then X rather than X then Y, which changes the order creatures crossing a tier edge on one step are retiered in;
  `PlayerWalkTierDeterminismTests` holds every tier settled after each step of a scripted walk and two walks equal.
- **The map's draw order** (`MapDrawOrder.Plan`, every draw): the row walk reads the occupied cells of the grid and
  its overscan on the layer shown (`IMapViewQuery.GetOccupiedCellsIn`), in its own order, and the flying shadows come
  from `GetOccupiedColumnsIn` (an `OccupiedColumnScan`: columns where any layer of a mask is occupied, which
  `OccupiedCellScan` is built on). When measured, the layer badges, since removed, took a second such scan. Release, seed 1, one populated neighborhood:
  60x34 tiles 25 -> 5 µs, 240x136 420 -> 82 µs, the same items.
- `Map.OccupantsInCell` is `AggressiveInlining`: split out of `GetOccupantEntityIdSpanAt` without it, every occupant
  read paid a call (`ProcessingTierSystem` +12%).

**Not used for aura exposure walks** (`AuraSystem.StartExposuresNear`/`ReEvaluateExposuresNear`). After a one-step
move the per-tile walk rules out nearly every tile by arithmetic and reads only the thin band where the old and new
diamonds differ; a scan reads every column mask of its rectangle and pays setup per row. Both a scan per diamond row
and one over the bounding square were about twice as slow at reach 8 and slower at reach 1 and 3. The scan pays where
every tile of a rectangle is read.

**Timing a short probe:** with tiered compilation on, identical builds swung up to 7x between runs as methods were
recompiled mid-run. Run a probe of a few seconds with `DOTNET_TieredCompilation=0`, with the old and new
code alternating in one process.

A separate bitset (64 tiles a word) pays over the byte masks only on scans around 64 tiles wide or more; none is that
wide today.

## Presentation

### Floating Text

Short alerts drawn in the world above the entity they concern: damage taken, heals, regen, status stacks
added, Dodge, Immune. Notifications keep carrying the full details. Named generically so XP gained,
Level Up and Skill Up join later as new `FloatingTextKind` values.

- **One publisher, `FloatingTextFeed` (Game.World), through the EventBus.** A new immediate
  `FloatingTextEvent`, separate from the player-only logging events (`EntityDamagedEvent` and so on):
  floating text is for anyone the player can see, needs an enum kind rather than free text, the health
  actually gained rather than the pre-clamp amount, and the crit flag. With no subscriber (headless) a
  publish costs one dictionary miss. A buffered event was rejected: nothing drains it headless.
- **Visibility is the Local tier.** The feed publishes only for `ProcessingTierLevel.Local` entities, which
  bounds regen publishing to the Local population. A camera panned more than 80 tiles from the player shows
  no text. Local is still far wider than the viewport, so
  `FloatingTextRenderer` skips a text outside the visible tiles (plus a 2-tile margin) before measuring it:
  without that, `MapWindow` draw doubled (0.38 -> 0.73-0.90 ms/frame windowed, Release, seed 1); with it,
  it is within run-to-run spread.
- **Only damage taken, above the entity taking it** (the player included). Nothing is drawn above an
  attacker for damage it dealt. A corpse shows nothing for damage it takes; the killing hit still shows.
- **Heals show the change in the HUD's rounded-up health**, `ceil(after) - ceil(before)`: a heal at full
  health shows nothing, and regen shows "+1" only on the visits that move the displayed number. No
  accumulator state. `ResourceGainCategory`/`ResourceLossCategory` (`Game.Resources`, shared with mana) are required parameters on `HealthHeal`/`HealthDamage`,
  so no caller can default a DoT to direct damage.
- **Status stacks are the count after a grant minus the count before**, at the two grant sites
  (`StatusEffectGrant`, whatever applied it), so a stack stopped by the cap or immunity is
  never shown. "Immune" is published there once per grant, not from `StatusEffectImmunity.IsImmune`,
  which runs once per stack. Standing immune in an aura repeats "Immune" on each re-grant, accepted.
- **Waterfall.** Each entity has two lanes, numbers (damage, heals, Dodge) on the left half of the entity
  and statuses (stacks, Immune) on the right, each releasing one text every 0.1 s -- one per frame put
  consecutive numbers ~1.5 px apart. Past 8 waiting, a text of the same kind, effect and flags is added
  into the newest waiting one, so totals stay exact. At most 256 texts at once; the oldest retires early.
- **Motion.** Rise 1 tile over 0.4 s easing out while fading 50% -> 100%, then drift at 0.4 tile/s while
  fading out over the remaining 1.6 s. Horizontal drift at 0.3 tile/s, random direction per text. Dodge and
  Immune fall and start at the bottom of the footprint; everything else rises from the top. Time is
  simulation frames, so text freezes while the game is paused. Constants in `FloatingTextChrome`.
- **Look.** Bordered (`ContrastTextRenderer`, fading the outline with the fill). Red damage, orange status
  damage, green "+N" heals, light green "+N" regen, white Dodge/Immune. A crit gets a yellow "!" and a
  1.5x -> 1x pop over 0.1 s. Stacks and Immune show the effect's icon: its `StatusEffect-<Type>` sprite if
  the manifest has one, else its registered glyph. Colours are floating text's own
  (`FloatingTextPalette`): `IStatusEffectDisplay` deliberately leaves colour to each consumer.
- **Not a particle system.** There is no second consumer; `FloatingTextMotion` and the pooled instance
  array are the pieces one would take over.
- **Found along the way: multi-tile targets were hit once per covered cell.** A multi-tile entity is in
  the occupant index of every cell of its footprint, and `ActivationEffectResolver` plus potion, scroll and
  wand activation applied their effects once per cell the shape covered. Each now resolves a target once
  per activation. This changed gameplay: the seed-1 headless fingerprint moved, and disabling only the
  resolver fix restores the old one exactly.

### FontService lifetime, and a test-only FreeType finalizer crash

- `FontService` (`Presentation/Fonts/FontService.cs`) is now `IDisposable`, disposing its owned
  `FontStashSharp.FontSystem` -- that type owns real native FreeType face/library handles
  (`FNA.NET.FontStashSharp` bundles FreeType as its built-in rasterizer, needed for
  `DroidSansJapanese.ttf`/`Symbola-Emoji.ttf` coverage the pure-managed StbTrueType path can't
  provide). Nothing calls `Dispose` in production (`PresentationBootstrapper.Build` creates exactly
  one `FontService` for the whole game process, harmlessly left for the finalizer at exit).
- The test suite used to construct 45+ independent `FontService` instances across ~21
  `Tests/Presentation/*` files, none ever disposed -- each undisposed native FreeType context only
  ever got cleaned up by its own finalizer, and enough of them competing for finalization near
  test-host shutdown caused an intermittent, unrecoverable `0xC0000005` access violation inside
  `FreeTypeSharp.FT.FT_Done_Face`. Fixed by `Tests/Presentation/TestFonts.cs`: exactly one shared
  `FontService` for the whole test run (matching production's own proven-safe single-instance
  case), combined with `[DoNotParallelize]` on every one of those 21 test classes -- a single
  mutable `FontSystem`'s dynamic glyph atlas is not thread-safe, and `MSTestSettings.cs` runs tests
  in parallel by default, so a genuinely shared instance without that attribute corrupted glyph
  measurements under concurrent access instead (a different, correctness-not-crash bug, ruled out
  before landing this). See `TestFonts.cs`'s own doc comment for the full reasoning, including why
  a `[ThreadStatic]`-per-worker instance (tried in between) still crashed intermittently and wasn't
  enough on its own.
- While chasing this, found (and fixed) an unrelated pre-existing flake:
  `MapWindowTests.HandleHotkeys_PressingArmedItemSlotAgainWithNoHoveredTile_DoesNothingAndStaysArmed`
  (and its Action-side twin, `...PressingArmedSlotAgainWithNoHoveredTile_DoesNothingAndStaysArmed`)
  failed independent of any of the above (reproduced against the file at `HEAD`, before any font
  work). Root cause: `MapWindow.Update` reads the real OS mouse cursor (`Mouse.GetState()`) every
  call to drive `UpdateHoveredTile` -- both tests looped `Update` 20 times expecting "no hovered
  tile" afterward without ever resetting it, so they were actually asserting against wherever the
  physical mouse cursor sat on the machine running them (confirmed via a diagnostic assert: a real
  run produced `HoveredTile={101,101,0}`, one tile from the player, inside the failing test's own
  Potion Burst/Range-3 footprint -- big enough to often catch a real cursor position, unlike the
  Action test's much smaller Adjacent footprint, explaining why only the Item one flaked
  reliably). Fixed by calling `mapWindow.UpdateHoveredTile(new Point(-1, -1))` (deterministically
  off-map) right before the final `HandleHotkeys` press in both tests.

### Item Details on hover + Item Details Comparison

- Inventory grids have no hover summary (the hotbar keeps its own). A grid reports its hovered cell to
  `ItemHoverDetails` every update: the item's name shows at once above the cursor (`CursorLabelContent`,
  UIEngine, owner-checked like `TooltipController`), and after 1s (`DetailsDelayFrames`) Item Details
  opens 16px below and right of the cursor -- clear of a double-click on the item. No title bar, no
  Close button (Escape still closes it, `CanUserClose`), not movable. It closes once the pointer has
  been off both its item's cell and itself for 0.3s (time to cross that gap); a context menu over it
  counts as on it.
- A hover opens Item Details once: closed while its cell is still hovered (Escape, Stop Comparison), it
  stays closed until the hover ends or starts over (`ItemHoverDetails`), or the next update would reopen it.
- A click only selects (`MapViewState.ItemSelection`: "Selecting several stacks in the item grids") and fires at once:
  `UiInputController` raises a double-click-aware element's first click immediately and the second, within
  the OS double-click time (`OperatingSystemDoubleClickTime`, user32 `GetDoubleClickTime`, 0.3s elsewhere,
  no buffer), as `DoubleClicked` in its place -- so such an element's single click must be harmless as the
  first half of a double-click. The old deferred single click was dropped with this. The candidate is
  remembered with its `Element.PoolReturnCount`, not through `Closed`: a grid's cells go back to the pool
  through `CloseAllChildren`, which never raises `Closed`, and the pool can hand the same instance back
  for another stack within the window.
- Shop pricing (band table, "Shop will not buy", receipt) is Item Details' "Shop" section while a shop is
  open: the grid the item was hovered in is its `IItemShopPricingSource` (it knows its side and stock),
  polled each update and rebuilt only when its cached rows change -- cached per cell, since Item Details and both
  sides of the Comparison window poll the same grid for different cells every update; drawn by
  `TooltipRowsElement` / `TooltipRowDrawing`, shared with `Tooltip`. An item cell's "Compare" goes through
  `ItemHoverDetails.Compare` with its grid as the pricing source, so the comparison's left side keeps its
  Shop section.
- Comparison is the Comparison window: see "Comparison window" below. It replaced a pinned Item Details with a second
  popup below it, and before that click-to-add columns, which overlapped unreadably once title bars went.
- `DisplayMode.WrapContent` (not `Fixed`) is required for correct re-measure across rebuilds -- a
  shrinking `Fixed` window re-measures against its own stale small size (was a real bug: Tags rendered
  over Description).
- Equipped-item comparison still open (blocked on Equipment).
- Comparison now works in shop mode and across the trade window: `InventoryItemStackCell.CompareState`
  (comparison eligibility) and `DealableQuantity` (what the open shop takes: "What a shop cell shows" below) are
  set independently (`InventoryGridContent.UpdateCompareState`/`UpdateShopDeals`)
  instead of one overwriting the other -- the green eligible-glow is comparison-only now, a
  shop-eligible item shows no glow, just its own price-line coloring. `TradeWindow`'s two columns are
  wired into the same comparison-aware click dispatch (`onItemSelected`) every other inventory grid
  uses -- the trade window counts as inside Item Details on its own (it joins the item windows' `ElementGroup` while open),
  never through the shop window -- confirmed live as a real bug when they shared one hook: the shop and
  trade windows are open *simultaneously* (unlike corpse-vs-shop, which really are mutually
  exclusive), so a single "pick whichever one's open" `Func<Rectangle>` made the shop window's own
  rectangle invisible the moment a trade session started, reading every click on the shop's own item
  grid as "outside" and closing/clearing the anchor (or the whole comparison) instead of selecting the
  shop item.
- `UiInputController.HandleMouseRelease` also gained `ExceededContentDragTapThreshold`, mirrored off
  `ResolveContentDrag`'s own existing tap-vs-drag distance check: a genuine content-drag (release past
  `ContentDragTapThresholdPixels` from press) now skips `DispatchClick` for the origin element --
  confirmed live as a second real bug, unrelated to the one above: `_activeInteraction.Element` still
  refers to the pressed cell for the whole gesture, so dragging an item cell anywhere used to ALSO
  fire that cell's own ordinary click on release (opening/toggling Item Details, or silently adding
  the dragged item to an armed comparison) purely as a side effect of the drop, not because the player
  clicked it.

### Action/item ToString formatting

`EffectFormatting.FormatEntry`, `ActionActivatorFormatting.BuildLines`,
`TargetSchematicPlanner`/`Element` (`Presentation/UI/Targeting`) -- all take plain `Game.Modules.Actions`
types, so a future Magic Menu gets them free. Frame counts always shown as seconds.

### Item Details: simple and advanced modes, values as used

PLAN-item-details-complete.md (complete 2026-11-20) has the decisions, each phase as built, and the comparison with
FF14 and WoW.

**Modes:**
- Item Details is **Simple** by default, and the mode button on the name row switches it to **Advanced**. The button
  is labelled with the mode it switches to.
- The choice is `ShellServices.DetailsMode` (`ItemDetailsModeSetting`), shared by both Item Details popups and Action Details
  for the session; a user setting is a TODO.
- The Comparison window has both modes: its own mode button reads and switches the same setting, and both sides follow
  it.
- The Workshop's details are always advanced.
- Simple leaves out:
  - Shape, Range and Area Size, which the grid shows;
  - Immediate timing (Delayed and Freecast show as one word);
  - body parts, "Locked Duration", the aura's edge strength and description;
  - every change after a value.
- The mode decides which sections and rows show, never which tooltips: a row shown in both carries the same tooltip,
  breakdown included (PLAN-details-simplification.md).

**Wording** (PLAN-details-simplification.md, complete 2026-12-02, has the full line grammar). Every effect is one short
line, its keyword coloured, from `EffectFormatting.FormatEntry(entry, EffectTextContext)` (names, mode and previews, one
record so a new input widens no call site):
- Lines are `FormattedText`, built with `FormattedTextBuilder`, never strings with markup; search, sort, comparison
  keys and tests read `.Text`. No view words an effect itself: costs (`CostText`), the hover and hotbar summaries and
  the Health window's modifier and status rows use the same phrases.
- **Colour the keyword, not the line**, in both modes: body text stays white, the word saying *what* ("fire damage",
  "Heal", "Mana", "Burning", "Caution", "Lava") is bold in its colour. The palette is one table, `EffectKeywords`:
  Health (`HealthBarPalette.TextColor`, a lighter tint of the full bar), Mana (the mana bar's full colour), Fire,
  Poison, Energy, Lightning (yellow, apart from Mana), Blast, Magic (light purple); physical damage and a modifier's subject are bold
  with no colour; an aura's name and dot take its glow colour; a terrain its contact's damage colour
  (`EffectTextNames.TerrainColorOf`). Every colour is also a markup name (`GameTextColorNames`).
- **A damage keyword's colour is its portion's type** (`EffectKeywords.DamageTypeColorOf`), never guessed from a
  definition's tags: **a hit is one line per damage type** ("12-15 **magic** damage", "8-10 **energy** damage"), each with
  its own amounts as used, breakdown and change, and no total line (`ItemComparisonStatExtraction.AddDamageStats`);
  a comparison sets a type's line against the same type's (`effect:damage:Damage.Fire`). A portion's flat damage is
  one amount unless it is a range (`DamagePortion`: either end may be left out; a minimum alone or a
  maximum alone is one amount, equal ends too; a minimum of 0 or more with a higher maximum is a range, and a minimum
  above its maximum fails the record), and one
  amount stays one with a bonus: "4 damage", its tooltip "Base: 2" and the bonus. Plain Physical is "4 damage"; a physical subtype is named, bold with no colour (white): "4 blunt
  damage". Where one line must hold the hit (a chained effect, a cost) the
  type lines are joined by ", " (`EffectFormatting.FormatEntry`). What is coloured by damage it deals -- a spell taught,
  a terrain -- takes its first hit's first type (`EffectKeywords.FirstDamageColorOf`); an immunity its first damage
  type, else its first status effect; Paralysis is Lightning.
- Shapes: "12-16 **fire** damage", "20% **Heal**", "**Mana** Drain 3", "+5 **Burning** (10s)", "+5 **Poison** (max 5)",
  "**Poison** Immunity (5m)", "+50% **damage** (10s)", "No **spells** (2s)", "● Size 3 **Light** Aura",
  "Ground becomes **Lava**", "25%: +3 **Burning**". A duration is a parenthesised suffix; a held grant shows none.
- Simple says what, Advanced adds how (body-part rules other than the body-part line, flat versus falloff, the target
  schematic, breakdowns); the advanced change suffix keeps its green and red.
- An entry with no case prints its type name, and `EffectFormattingTests` fails any built-in record that does.
- `EffectTextNames` carries tags (with plural names, `GameplayTagRegistry.GetPluralDisplayName`), terrain, status
  tick lengths (`IStatusEffectDisplay.FramesPerDurationTick`), modifier sources and items. Each is optional, with a
  raw-name fallback, so the hover and hotbar summaries need none of them.
- There is no "Stackable" line: nothing stacks with itself ("Buffs from one definition never stack").

**Values as used.** The player is the source and the target has no modifiers:
- Each entry works out its own amounts with `IEffectEntry.PreviewAmounts`, beside `Apply` and through the same
  helpers.
- While previewing, `EffectContext.AmountPreview` is set. `StatModifierMath.GetEffectiveValue` and
  `AbilityScoreTagBonus.Compute` then record each step they fold in as a `ValueContribution`, and `EffectDurations`
  records a scroll's multiplier.
- A percentage of the target's maximum keeps only its multipliers (`EffectAmountPreview.EndFraction`).
- `GameViews.ActivationPreviews` runs a preview for the player (`Preview`), for an aura at a strength (`PreviewAura`,
  through `AuraDefinition.MagnitudeAt`, the tick's own rule) and gives a change stamp, so Item Details rebuilds only
  when the player's modifiers or ability scores change.
- Advanced mode shows a changed value's change after it, "(+7)" or "(x2)", green for a rise and red for a fall,
  in the same formatted line (`LineStyle`, `ActivatableDetailsSections.AddStatLine`).
- Its tooltip is "Base" and each step, with no total, which the line already shows; a damage range changed by the same steps is one list, "Base: 10-14" then each step (`PreviewedValueText`).

**Comparison.** The compared side shows its difference from the baseline in both directions ("(+25%)", "(-3s)", in
its `StatUnit`), and a mark column holds a green plus or a red minus beside it; the baseline is plain (see
"Comparison window").

**Sections, top to bottom:**
- the name, with the buttons top-right;
- "Active", the blocker and "Cooling down";
- Effects, each `AuraSourceGrant` followed by its aura's section: a heading, "Each second" at the grant's strength,
  the reach as a diamond shaded by falloff, and in advanced mode the source and edge strengths, the strength rules,
  the edge's effects and the description;
- Cost;
- Activation (a toggle has no grid or targeting lines);
- Resources (a wand's charges);
- Opens into (`ItemFactsText.Contents`);
- the description;
- the gold row ("Sell price", or "Buy price, sell price"; the open shop's flat prices through
  `IItemShopPricingSource.ReferencePricesFor`, else `GoldValue`);
- the Shop section;
- the restrictions (`ItemRestrictions.Of`, today only "Untradable");
- the tags.

**One screen.** Every built-in item fits a 1600x900 window with about half to spare (tallest 456 px). Every built-in
comparable pair, in both modes, fits the Comparison window's budget below the shrunk grid windows (see "Comparison
window").

### Comparison window (2026-12-05)

PLAN-side-by-side-comparison.md has the decisions, Phase 1's measurements and each phase as built.

**One window, built from the details content.** Item Details and Action Details have no comparison mode. What they show
is content any host builds a section at a time (`IDetailsContent`: `ItemDetailsContent`, `ActionDetailsContent`;
`DetailsSection` in `DetailsSections.InOrder`; `Build(section, host, width, DetailsColumn)` builds nothing for a section
it lacks). The details windows build every section into themselves; `ComparisonWindow` builds each section into a row
of columns.
- **Columns.** One baseline and one or more compared (`ComparisonColumn`: content, or a message in its place, under an
  optional title; a title row only when a column has one). The game compares one column at a time; the Workshop's
  Compare Previews compare Draft and Unsaved against Master (`ContentEditingTab.DetailsContentOf`, `ShowsTopRow` off).
- **Sections line up; lines within a section don't.** Each section row is as tall as its tallest column, so every
  section starts at the same height in every column. A section no column has takes no row. Lines aren't paired by key:
  pulling them out of their groups would stop each column reading as its details window.
- **The baseline is plain; each compared column is numbered and marked against it** (`ComparisonLineStyles`, one per
  compared column, `SetBaseline` from the baseline's definition and preview in the mode shown). Every line keeps its
  own text colours (damage types and status effects are coloured, so better and worse can't be a colour); its suffix is
  its difference in both directions, never the advanced change, and a narrow column before it (`MarkColumnWidth`)
  holds a green plus or a red minus level with each better or worse line (`LineStyle.Mark`, `ComparisonMark`, carried
  on the line as its `Tag`, drawn in `DrawContent`). Nothing for an equal or uncomparable line, nor with no baseline
  content. A line the baseline lacks is better unless `ItemComparisonStat.ValueWhenAbsent` makes it comparable: a
  cooldown, a windup or an action lock against none is worse.
- **Both modes.** The window's mode button switches the session's one setting (`ShellServices.DetailsMode`); both
  sides follow it. Tooltips are each side's own, breakdowns included.

**Compare mode** (`ItemComparisonController`, `ActionComparisonController`, one `ComparisonWindowController`):
- Compare (a details popup's button or a cell's option) closes every details popup and opens the window with the
  anchor on the left and the right saying how to choose. Starting one compare mode ends the other.
- **Hover previews, click chooses.** A comparable cell (the same activator type) previews on the right at once; a click
  keeps it; when the grid that previewed hovers nothing the chosen one comes back (`IDetailsPopup.TryPreview`/
  `EndPreview`/`Choose`, through `HoverDetails`), so the player can cross to the window's tooltips. Anything else is
  greyed, under the refusal cursor, with only its name. No details popup opens while comparing.
- It ends on Stop Comparison, the window's close button, a right press, Escape, or the window holding the anchor
  closing. A side whose stack goes keeps its definition; a chosen one that is gone is let go at the next hover-out.

**Placement** (`ComparisonLayout.Plan`, pure; numbers in `ComparisonChrome`). Laid out once as compare mode starts and
never re-laid on a hover or click, so nothing moves under the pointer:
- The open grid windows -- the Inventory, the loot window, the trade window and the shop, in their order on screen; for
  actions the Actions window -- go in one row along the top of the usable area (right of the sidebar, above the
  hotbar fully expanded), centred, each its own width and shrunk to the height left above the comparison's budget
  (`HeightBudget` 500, the worst built-in pair with its top row) in whole icon rows, never fewer than
  `MinimumGridRows` (3; at 1600x900, 229 px). One the row has no room for is left where it is; the anchor's window is
  always taken.
- The Comparison window goes centred below, a `Gap` under the row, and grows downward to the hotbar, scrolling past it.
- Each grid window holds a locked, scrolling `TemporaryPlacement` (`Element.PlaceTemporarily`): no move or resize
  meanwhile, a scrollbar when its content no longer fits, widened by the bar's thickness and the row planned again so
  its grid keeps its width. The anchor's cell is brought into view. A shop or loot window that gains a row meanwhile
  resizes only its grid (`Element.IsTemporarilyPlaced`) and fits itself afterwards.
- Ending the comparison any way disposes every placement: each window is back exactly where and as big as it was. A
  window closed meanwhile is let go (its placement ended with it, never written to the pooled element after).
- `ComparisonSizeMeasurementTests` opens the real window on every built-in comparable pair in both modes and fails one
  taller than the budget. Not covered: a live player's status lines and a shop item's Shop section, which can push a
  pair past it (the window then scrolls).

**Recording and restoring a placement is UIEngine's, for any element** (`ElementPlacement`, `CapturePlacement`/
`RestorePlacement`, `TemporaryPlacement`; `ElementPlacementTests`): position, display mode (and the one a minimized
element restores to), Fixed size, minimum, authored maximum, `CanUserMove`/`CanUserResize` and vertical scrolling --
never content (the scroll offset, focus, tree order). A restore is one layout pass; a root is kept on screen. One
temporary placement per element at a time (a second throws); `MoveTo` re-places without re-capturing. A tiled child's
position is restored but tiling decides it.

### Actions window, menu commands and the sidebar (2026-11-25)

PLAN-actions-window.md has the decisions and each phase as built. The Actions window is the Inventory window's shape
for the player's actions, and the precursor to the Workshop's Actions editor.

**The window and its tabs:**
- Opened by the Actions menu command (U by default), cascading left of the Inventory window. `ActionsWindow` is a
  `TabbedContent` over `ActionGridContent`: Menu, Core, a gap (`TabDefinition.StartsGroup`), All, then a tab per
  Action category tag (`GameTagDomains.ActionCategory`). All excludes Menu and Core.
- **Core** is a field on the action (`ActionDefinition.Core`, codec key `core`), not a tag: Dodge, Quick Attack and
  Power Attack. Every crawler (`SpawnFlags.Crawler`) has them, resolved last by `EntityActions` after its own grants,
  applied parts and spawn blueprint; `ActionCatalog.CoreActionIds` comes from the summaries, never a whole-catalog
  enumeration.
- One `GridControlToolbar` is shared by every tab (sort, "Card view", search), so a tab switch keeps the search text
  and the search box's focus. The grid rebuilds on `ActionStateView.GetActionSetVersion` and draws blocker, cooldown
  wedge, costs, the toggle marker and the bound key each frame without a rebuild.
- A cell double-click or its menu option arms an action as a first hotbar press would
  (`ActionTargetingController.ArmActionFromWindow`) or runs a menu command; the option's Enabled is that path's own
  answer. A cell drags only onto a hotbar slot (`ActionCellDropRefusal`). A click only selects, as an item cell's
  does; `MapViewState.SelectedActionId`/`SelectedMenuCommandId` glow the cell and every slot bound to it until another
  is selected or the window closes.

**Menu commands -- the third bindable:**
- Commands are Presentation's alone (`MenuCommandCatalog`, `BuiltInMenuCommands`: Health, Actions, Inventory, Ability
  Scores, Switch targeting mode). Game stores only the binding (`MenuCommandHotkeyBindingComponent`, an opaque Guid) and
  never knows what a command does; `HotkeyBindingCommands.ClearSlot` clears all three kinds.
- The four HUD buttons are replaced by a sidebar of five slots (Menu1-Menu5, Y U I O P) beside the hotbar. **Both bars
  work the same**: one key handler (`HotbarKeyInputHandler`, which also flushes a buffered press every frame), and any
  slot holds an action, an item or a command. Whether a press works while paused is the bound thing's: a command runs,
  an action or item may be armed but not activated ("Denied while Paused", `ActivationRefusalCursorText`); a drop --
  armed or dragged -- lands, since dropping is inventory management, not an activation. F-key
  commands are never bindable.

**Action Details and Compare:** one lifecycle for both details popups, extracted from Item Details:
- `DetailsPopupController<TWindow>` (placement, the pointer-away grace, light dismiss), with
  `ItemDetailsWindowController` and `ActionDetailsWindowController` thin subclasses.
- `HoverDetails<TTarget, TContext, TPopup>`: the name at once, the popup after `HoverDetailsTiming.DetailsDelayFrames`
  (1 s), held back during a drag. `ItemHoverDetails` and `ActionHoverDetails` derive from it.
- `ComparisonLineStyles` numbers and marks the Comparison window's compared lines; `ComparisonInputHandler` over
  `IComparisonMode` ends either compare mode.
- `ActionComparisonController` mirrors `ItemComparisonController` with its own
  `MapViewState.CompareRequiredActionActivatorType`, so an action comparison never greys items; starting either compare
  mode ends the other. `ActionDetailsCoordinator` wires them.
- `ActionDetailsWindow` takes an optional `ActionDetailsUser`: with one (the game) it shows the Active line, blocker,
  cooldown and values as used; without one (the Workshop) it is the definition alone, always Advanced. A menu command
  shows its description and the keys of the slots holding it.

**Comparison rules** (`ItemComparisonStat.ValueWhenAbsent`): a shorter cooldown or windup is better and none is best;
a cost compares only with a cost of the same resource at the same point (use or upkeep), less being better and none
best. Costs are one line per entry, as the player would pay them (`ItemComparisonStatExtraction.ExtractCostStats`). A
Delayed activation's lock reads "Windup: 3s" and compares only with windups. A cooldown paid in movement
time (Dodge) shows the user's step in seconds, with its reason in Advanced mode's tooltip.

**Icon and Card views** (`GridView`, `GridViewSetting`, one per window kind in `GridViewSettings`, held for the
session): the "Card view" checkbox on the Inventory and Actions toolbars. While a shop is open the player's Inventory
window's checkbox switches the shop's view (`InventoryManagementWindow.ViewSettingInEffect`), which both sides show;
the shop window has no checkbox of its own. A card outside a shop shows no price (`ShopItemStackCell.ShowsPrice`). The
loot window and the trade columns don't change. The Inventory and Actions windows are `InventoryChrome.WindowWidth`
(920 px: 24 icons or 4 cards a row, scrollbar or not); the shop is two cards and a scrollbar wide, 11 icons in Icon view.

**Root causes found on the way:** a raise to front raised a child rather than its window (an icon drawn over a key
label); focus kept on an element returned to its pool (`UiInputController.ReleaseFocusIfPooled`); `TabbedContent`
updated its active tab twice a frame (every tabbed window's hover delay ran at double speed); a confirm after a mode
swap of a self-centred action always resolved in Ground mode rather than the current one; a toggle aura carried by a large entity was
centred on its anchor tile rather than its footprint's middle (`AuraSystem.SourceTileOf`).

### Inventory tabs/search/sort/GridControl/Toggle

- Auto-generated per-category tabs (`InventoryTagQueries.GetItemCategoryCounts`): one per `Item.*` tag
  a held stack has, parents included (a potion is under Consumable and Potion), sorted by stack count
  then display name. Other tags (Self, Healing, Fire, Magic) are never tabs; see "Gameplay tags".
  `TabbedContent` supports scrollable, runtime-rebuildable tabs. User-reordering and a custom-tag
  trailing tab still open (see TODO.md).
- **One cell per stack, in every grid.** Units share a stack when they are interchangeable: the same item, an equal
  `Override` and the same cooldown (`InventoryActions`' `StackTemplate`). What a unit has of its own -- a wand's charges, a
  lit toggle, a cooldown -- is in those, so it is what keeps two stacks apart, and nothing else marks a stack as
  different: a wand fired down to another stack's charges joins it. A cell therefore always has one `StackInstanceId`,
  and a click, a drag, a hotbar binding or a menu option always means that stack. An earlier version folded every stack
  of an item into one cell, badged "+", that expanded on click (removed 2026-12-23): a folded cell named no one stack, so
  every action on a cell needed a second rule for it or refused it. Ties in a sort order break by item and then by
  stack, so an item's stacks that tie sit together.
- `InventoryGridContent.SortOrder`/`NameFilter`, driven by `GridControl` -- a fully
  generic (non-Inventory-specific) row of grid controls (count, sort, `DebouncedTextFilter` search,
  toggle list) via `InventoryTabContent`.
- Tab search: debounced (300ms) ghost-text box (`TextBox.GhostText`); shared logic lives in
  `DebouncedTextFilter`.
- `Toggle` (`Presentation/UI/Toggle.cs`): generic checkbox widget -- bordered square +
  `LabelPosition`-placed label, `Action<bool>` callback. Not Inventory-specific despite landing there
  first.
- `InventoryItemStackComponent.FirstAcquiredUtcTicks`: stamped inline at construction
  (`= DateTime.UtcNow.Ticks`), the same "assigned in the property initializer, not a ctor param"
  shape as `StackInstanceId` -- every genuinely-new-stack call site in `InventoryActions` gets a
  fresh timestamp for free, while merging into an existing stack only
  ever mutates `Quantity` in place, leaving it untouched. A new stack in the
  player's inventory is stamped as acquired now, however long it sat where it came from. Powers the "New" sort option
  (`InventorySortOrder.RecentlyAcquiredDescending`).

### Context menu

- `DropdownController` (UIEngine) opens every list: a right-click's context menu through `ContextMenuController`
  (`OpenAt`, at the cursor) and a field's choices (`OpenBelow`). Each source supplies its own `DropdownOption` list
  (shared mechanics, distributed content). One list is open at a time; opening another closes it and its submenus.
- The map's right-click menu (`MapWindow.TryOpenEntityContextMenuAt`) stacks every occupant's option group under a
  heading with its name, then the structure's and terrain's names, then Admin Mode's neighborhood and "Tile (x, y)"
  groups. The same `Element.OnRightClicked` hook drives the other menus (Window Close/Close All, notifications, an
  inventory item's options, the hotbar, currency).
- **Headings and indentation** (`PLAN-context-menu-cleanup.md`): a heading is a plain label row, not bold. A menu
  opened with `indentsUnderHeadings` (`ContextMenuController.Open`, `DropdownController.OpenAt`, `Dropdown.Show`; off
  by default, never for a list under a field) moves every option after a heading in by `Dropdown.HeadingIndent`. The
  whole row moves -- checkbox, icon, label and hotkey -- because the indent is the row's `Element.ContentIndent`
  (`ElementHierarchyOptions.ContentIndent`): where its tiled children start, before `LeadingTileInset`, and where
  `Toggle` draws its checkbox. The row itself stays full width, so its fill and highlight do too. The map's menu
  indents; the browser filter menus don't.
- **Submenus open beside their menu.** An option built by `DropdownOption.Opening` (">" in its hotkey column) opens
  its options as a second `Dropdown` beside the row that chose it, the parent staying open with that row highlighted
  (`Dropdown.OpenSubmenuIndex`). `DropdownController.PlaceBeside`: against the parent's right edge with its first row
  level with the opening row, against the left edge when the right would leave the screen, moved up (never flipped) at
  the bottom; a submenu taller than the screen scrolls. Any depth (Admin Mode's "Grant loot box" is three levels).
  - What opens one: choosing its row -- a click, Enter, or Right. No hover-to-open.
  - What closes one: choosing its row again, choosing another submenu row in the same parent (which opens that one
    instead), a press on the parent off its options (a heading, empty space), the parent scrolling, Left, or Escape --
    each closes the menus below that parent and returns the highlight to the row. Escape on the root closes it. An
    ordinary option runs and closes every menu; a checkbox option turns and keeps them open. A press outside every
    menu closes them all (the controller is the one `ILightDismissable`; every open menu counts as inside), and a right
    press closes them and goes on.
  - Keys go to the deepest menu (`HandleNavigationKey`). Left and Right are taken only when they close or open a
    submenu, so a field's text box under its list keeps them. Typed characters search the deepest menu and move its
    highlight, choosing nothing (see "Type-ahead").
  - The root is one `Dropdown` kept for the controller's life. A submenu is taken from the element pool when it opens
    and added to the `ContextMenu` layer last, so it draws and is hit above its parent. A closed submenu is hidden at
    once and taken out of the layer and returned to the pool when the next menu opens -- never inside the click that
    closed it, which may still be running in one of its rows. Opening one rebuilds only it, never the menu whose row
    was chosen, so nothing waits a frame.
- **The target a menu is open for.** A context menu may name the element its options act on
  (`ContextMenuController.Open(..., target)`, `DropdownController.OpenAt`), and `IsOpenFor(element)` is true until the
  menu closes, however it closes (an option, Escape, light dismiss, another list opening), or the element is closed
  (its `PoolReturnCount` moved, so a pooled instance's next use is never the target). The target draws its highlight
  from that -- never a flag set on open and cleared on close: an inventory cell reads it each update
  (`InventoryGridContent.UpdateSelection` -> `InventoryItemStackCell.IsContextMenuTarget`), a hotbar slot as it draws
  (`HotbarContent.AddSlotHighlights`). The look is `GridCellHighlights.ContextMenuTarget` (`WindowPalette.ContextMenuTargetGlow`,
  sky blue, inside and out), shown over selection (gold) and hover (white). A grid that rebuilds its cells while the
  menu is open moves it to the new cell showing the same stack (`ContextMenuController.Retarget`), or highlights none
  when the stack is gone.
- **Everything showing the same stack highlights with it.** An element that shows item stacks is `IShowsItemStacks`
  (`ShowsStack(entity, stack)`): an inventory cell its stack, and a hotbar slot the player's stack it is bound to. A cell or slot
  highlights when the menu was opened for it or its target shows a stack it shows (`ContextMenuItemStacks.IsAbout`,
  through `ContextMenuController.Target`): a cell's menu lights the hotbar slots bound to its stack and that stack's
  cell in every other grid (another tab), a slot's menu lights every cell of its stack.

### Inspection V2 / Player selection menu

`InspectionWindow`/`InspectionWindowContent` replaced debug-only `SelectionWindowContent`. Basic mode
(click tile): curated view. Detail mode (right-click -> Inspect): single-target follow, shared
cooldown, always appends the old raw `ComponentInspector` dump as an Admin section. Skill-gated content
depth still open (blocked on Skills).

Basic mode ends with one block per aura reaching the tile (2026-11-07), strongest first: "Aura: name", its
strength there, "From:" the aura's credit (`AuraView.CopyAurasAt`, the same `AuraField.PowerReaching` credit
kill credit uses, with no entity left out; omitted when the credit is the aura itself), then the definition's
`Description` (content key `d`, written for the player). The list is re-read only when the tile or
`AuraView.Version` changes, and the window rebuilds only when it differs.

**Subject block layout and characteristic icons (2026-11-20).** An entity's and a tile's portrait are 80 px. Beside
an entity's portrait, the right column stacks:
- name, race, class and "Unsimulated";
- the characteristic icon row, with 6 px above it so a full icon never touches the text;
- the health bar, as wide as the column.

The header is as tall as the portrait or the column, whichever is taller, and an aura block, which has no portrait, is
as tall as its rows.

A **characteristic icon** is a small icon with its own tooltip, one per thing worth telling about the entity at a
glance:
- `CharacteristicIcon` is a value: tooltip text, then a sprite name and glyph or a footprint.
- `CharacteristicIcons.For(OccupantView)` lists an entity's icons in order. A new icon is an entry there, not a new
  element, and the inspector builds each with `IconElement` or `FootprintIconElement`.
- Icons are never compared side by side, so each must read alone.

The first icon is **Size**:
- The category is Game's one rule, `EntitySizeCategories.Of(footprint, kind)` (`Game.Blueprints`): Tiny when the
  entity is Tiny, else the footprint's largest dimension (1 Normal, 2 Large, 3 Huge; a 1x2 is Large).
- Tiny draws `⁘` (sprite name `characteristic-size-tiny`). Any other size draws the entity's own footprint, one
  square per tile (`FootprintIconElement`), on the scale of the largest footprint
  (`ResolvedBlueprint.MaximumFootprintTiles`). A 1x1 is visibly smaller than a 2x2, and a larger maximum later only
  makes the squares smaller.
- The tooltip is `Size : <category>` then `Footprint : <columns>x<rows>`.
- It is read from `IMapViewQuery.TryGetOccupant`, which a skeleton answers, so an unsimulated creature shows its size
  without being built.

### HealthWindow

Red-heart `Button` (`HealthWindowController`) opens
`HealthWindow`: three columns -- the body parts (one bar per part, modifier-effective current/max,
with that part's burning line; no header, the window's title says Health), then Buffs (buff
modifiers, immunities) and Debuffs, each under an always-shown header (status effects, the potion cooldown, then debuff modifiers; each effect has its own
duration formula -- no shared "remaining" field exists).
`WindowLifecycle<T>` (renamed from `WindowSlot<T>`) now shared by 3 window-toggle consumers. Not done:
Vital/disabled state per part not shown; parts list in pool order, not anatomical position.

### Ability Score window

`AbilityScoreWindow` (`Presentation/UI/AbilityScores/`) exists alongside Inventory (same
Folder+pooled-Window pattern). Displays the 5 Core scores' `Total` + a buff/debuff origin popup
filtered from `MultiComponentPool<StatModifierComponent>`. Stat-point assignment on level-up blocked on
level-up existing.

### Text input + Text Input Enhanced Features

- `TextBox : TextWindow` (reuses wrap/scroll/draw). Three input hooks: `OnTextInputAction` (typed
  chars, via FNA `TextInputEXT.TextInput`), `OnKeyPressAction` (Backspace), `OnHotkeysAction` (Enter,
  Shift+Enter for multiline). `TextSubmitted` event; auto-focus-redirect into a window's first TextBox
  (`Window.NextTextBoxAfter`).
- Enhanced: cursor-addressable editing, arrow-nav (incl. word/line jump), click/double/triple-click
  select + drag-select, blinking caret, full selection (Ctrl+A, word-delete), Ctrl+C/X/V clipboard,
  key-repeat, I-beam cursor, single-line horizontal clip-scroll.
- Not landed: undo/redo, TextBox context menu wiring -- see TODO.md.
- First consumer: quest-composer popup (`GameShellBootstrapper.OpenQuestComposer`) -- **TEMPORARY**,
  keep until a real second TextBox consumer exists (per project memory).

### Text copy to clipboard

Resolved via Ctrl+C/X (Text Input Enhanced Features), not click-to-copy (rejected -- too easy to
trigger by accident, conflicts with `TextWindow.OnContentClickAction` firing before `Clicked`).

### Investigate TextWindow draw cost

Root cause: every `NotificationCenter` popup built `CanUserScrollVertical = true` unconditionally ->
`RequiresContentViewport` true -> 2x SpriteBatch End/Begin + Viewport/Scissor swap per popup per frame
regardless of overflow, flushing the whole frame's batch early. Fixed: (1) `Element.Draw`'s
child-scissor pass only runs when `_children.Count > 0`; (2) `NotificationCenter.ShowActive` turns
scrolling back off post-`Initialize()` if `MaxScrollOffset` is 0.

### Scrollbars

- **Visibility**: `ScrollbarVisibility` on `ElementChromeOptions`, `Auto` by default. A bar shows on an
  axis only while that axis is scrollable and overflowing (`MaxScrollOffset` > 0.5 px). `Hidden` still
  scrolls with the wheel but never draws or reserves anything: MapWindow (its camera is its own
  scroll), Tooltip (forces `CanUserScrollVertical` as a render-path workaround) and TabbedContent's
  tab strip (too short for a bar; see TODO.md "Scroll buttons for narrow content").
- **Gutter, only while shown**: a shown bar takes `WindowChrome.ScrollbarThickness` (8 px) out of
  `ContentSize` along the right/bottom of the content background, so content reflows instead of
  being covered. Rejected: overlay (covers the rightmost grid cells/text) and an always-reserved
  gutter (wastes space on windows that fit, doubles up on the nested Inventory body/grid pair).
- **Settle loop** in `Element.Measure`: size, measure children, recompute scroll bounds, and
  re-measure if `Auto` now wants a different bar state -- at most once more per axis (Debug.Fail
  past that). It converges because content only grows as its width shrinks.
  - Changes found outside `Measure` (a child added, removed, shown, hidden, resized or moved:
    `OnChildLayoutChanged`) go through `SettleScrollbarsOutsideMeasure`. It does nothing inside the
    element's own `Measure` (`_measureDepth`), and defers to the end of an open `BeginLayoutBatch`.
  - WrapContent: a capped WrapContent element (a `TextWindow`, or any element whose children reach its
    cap) scrolls. It adds the gutter within its own `MaximumSize`.
- **`ContentResized`**: raised at the end of `Measure` whenever `ContentSize` changed. A gutter
  changes `ContentSize` without `CurrentSize`, so `Resized` misses it. Anything laying children out
  from `ContentSize` should listen to it: `InventoryGridContent` does. Its `RebuildCells` runs in a
  layout batch and loops, rather than re-entering, when a rebuild is requested during one.
- **Input**:
  - `ElementDragInteractionKind.ScrollThumb`/`ScrollTrack` carry an `ElementInteraction.ScrollbarPart`.
  - Thumb drag is measured from the offset at press (`Element.DragScrollbarThumb`).
  - Track press pages one visible length toward the cursor. Held, it repeats after 0.4 s every
    0.05 s, only in the press's own direction, so rounding can't make it page back and forth.
  - Precedence: an element's own bars before its children. A bar inside a resizable ancestor's
    10 px resize band wins over resize (`TryHitTestScrollbar`), except in the corners.
  - A bar press raises the window but never changes focus or fires a click.
  - Hover and pressed thumb colours are in `WindowPalette`. The cursor over a bar is Arrow, TextBox
    included.
- **Wheel**: vertical by default. Horizontal when the element only scrolls horizontally, when Shift
  is held, or over its horizontal bar -- each only if horizontal scrolling is allowed at all.
- **Not planned**: keyboard scrolling (PageUp/PageDown/Home/End), arrow buttons on bars.

### Element draw steps: one order for every element (2026-12-25)

Plan: `PLAN-element-draw-steps.md`. Replaced TODO.md "Separate the drawing of backgrounds, borders, content and titles across UI
elements".

- **`Element.Draw` isn't virtual.** Every element draws in one order: border, glow, header fill, header, background, highlights under the
  content, content, children, overlay fill, overlay glow, highlights over the content, labels, scrollbars, tooltip indicator, focus border.
  An element says what a step shows through that step's own member, and `DrawContent` draws only its content.
  - Before this, the focusable controls drew their focus border in overrides of `Draw`, so a focused control that was hidden still showed it.
- **Highlights are asked for, never held** (`ElementHighlight`: a fill, an outline or a glow; `AddHighlightsUnderContent`,
  `AddHighlightsOverContent`). They are worked out from the element's state at each draw, into one list the render service reuses, so none
  can outlive its state or come back from the pool. `SetGlow` and `SetOverlayGlow` stay for a glow switched on once or pulsing, which needs
  its clock.
  - Fills, outlines and inward glows lie inside the border, which stays crisp; outward glows start at the outer edge.
  - Highlights are data, so tests check them with no graphics device. The order inside `Draw` isn't tested, only looked at.
- **Text over an icon is above every glow.** A hotbar slot's key, costs, count and countdown are `DrawLabels` (with `HasLabels`); a grid
  cell's highlights are all under its content, so its text already is.
- **The grids share one set of highlights** (`GridCellHighlights`), whatever the cell shows.
- **A click on a border is a click on the element.** `HandleClick`, `HandlePress` and `HandleDoubleClick` move a point on the border to the
  nearest one inside, so nothing is told of a position outside its own content. A window's resize edge is found first.
- **Still content:** `ToggleActiveMarker` (it marks the icon, not the cell), the rows of `ListView`, `Dropdown` and `Tooltip`, whose
  backgrounds their owner draws, `Toggle`'s checkbox, `ColorField`'s swatch and `SplitPane`'s splitter.
  `GlowsAreDrawnByElementStepsArchitectureTests` names the only callers of `GlowRenderer.Draw`.
- **A count and a key look the same on a slot and a cell.** `ItemIconRenderer.QuantityFontFor` with `DrawQuantityBadge`, and
  `HotkeyKeyLabel`, are the only sizes and places. The count's left edge is the key's (`HotkeyKeyLabel.Padding`), and it stands clear of the
  bottom edge's inward glow. An item's cost is at the bottom right, since its count is at the left; an action's is at the left.
- **The wider inventory** (920 px) takes most of a 1600 px screen:
  - `TradeWindowRow` lays the inventory, the trade window and the shop out as one row.
  - A comparison narrows the widest grid window when that lets all of them into its row (`ComparisonLayout`).
  - A shop or loot window is placed once it has fitted itself, by its own size (`TargetedWindowLifecycle`).

**Measured** (windowed Release, seed 1, frames 600-2400, 4 runs a side, alternating, against the commit before). Temporary copies of both
builds kept simulating with the Inventory window open in Icon view, holding 60 more full stacks than the player starts with. Median
milliseconds a frame of processor time, with the runs' range; the graphics card wasn't measured:

| | Before | After |
|---|---|---|
| Whole UI draw (`Shell.Draw`) | 0.381 (0.378-0.436) | 0.397 (0.377-0.419) |
| Inventory window | 0.105 (0.099-0.111) | 0.099 (0.090-0.108) |
| Hotbar, sidebar and what else draws above the menu dim | 0.031 (0.031-0.035) | 0.036 (0.033-0.037) |

- **No cost past the spread between runs.** The hotbar may cost 0.005 ms more; its ranges overlap. So the extra virtual calls stay as they
  are, with no flag to skip them.
- The after build has the wider inventory window too. Every run held 60 fps.
### Element sizing: caps, constraints and the parent's reaction (2026-11-01)

From PLAN-wrapcontent-sizing.md (TODO "WrapContent parent sizing collapses when a child resizes itself
after attach").
- **Cap and constraint are separate.**
  - `MaximumSize` is the cap the author set (`Layout.MaximumSize`, `SetMaximumSize`), or the screen
    (`UiRenderService.ScreenSize`, the back buffer, read live) when none was set. Measure never writes it.
  - `AvailableSize` is the space the last measure offered.
  - Every clamp reads `EffectiveMaximumSize`, the smaller of the two; a root's is its `MaximumSize`.
  - Before this, `Measure` overwrote the author's cap with the space offered, and `Build` defaulted an
    unset cap to the parent's content size or the element's own starting size. That lost caps, and
    left windows that could never grow past the size they were built at.
  - The screen is only a fallback, not a chosen limit; see TODO "Global hard minimum/maximum element
    sizes".
  - A host whose back buffer changes calls `UiLayerStack.MeasureAndArrangeRoots` (the Workshop, from
    `WorkshopShell.Resize`).
- **One answer whoever measures.** A child re-measuring itself (`MeasureAndArrange`) is offered exactly
  what its parent's own pass would offer it (`ContentSizeOfferedToChildren`). A WrapContent element
  offers its children the most its content area can be within its cap, after border, title bar,
  padding and scrollbars. Before, a child measured against a WrapContent parent's previous content
  size (itself), and the parent's pass then offered it something else.
- **A WrapContent element keeps to its cap**: it stops there, and content past it is clipped or
  scrolls.
- **WrapContent's `ContentSize` excludes padding and scrollbars**, as Fixed and Fill always did. It
  used to include the padding, so its clip ran past its background and its scroll range came up short.
- **The parent reacts to a child in one place**, `Element.OnChildLayoutChanged`:
  - **What it does:** a WrapContent element re-fits (and so on up its WrapContent ancestors), deferred
    to an open layout batch. Any element's whole reaction waits for the end of one, re-tiling included, so a tiled
    child has no position until then (a list of 1,800 rows took seconds when each row re-tiled the rest). Any other element
    re-tiles if it tiles its children, then recalculates its scroll range.
  - **Who calls it:** `MeasureAndArrange` (when the size changed, or the element was attached or moved
    since), `RemoveChild` and the `IsVisible` setter. Showing a child measures it first, since a
    measure skips hidden children.
  - `TextWindow.RelayoutText` is a `MeasureAndArrange`, so a text change resizes like anything else.
  - Before, a resize from text, a visibility change and a move each skipped some or all of this: the
    Inspection window's component dump left gaps until scrolled.
- **`ChildrenExtent`** is what WrapContent sizes around and a scrolling element scrolls over. Tiled
  children are taken where `RetileChildren` will put them, since `Measure` runs before `Arrange`.
- **Chrome setters lay out nothing** (`ContentPadding`, `CanUserScroll*`, `ScrollbarVisibility`,
  `SetMinimumSize`/`SetMaximumSize`); their callers lay out afterwards. Announcing them is in TODO
  "Complete the Engine and UIEngine hooks, used or not".
- **A Fixed element with no `Size` is 0×0** until something sizes it. That is legitimate when it is
  sized before it is shown (the shared `Dropdown`, `TradeWindow`); the audit is in TODO "Global hard
  minimum/maximum element sizes".
- **A Minimized element's children are out of play**: not measured, drawn, updated or hit-tested, wherever
  they sit, until it is restored (its own content -- `IElementContent.Update` -- still ticks: the
  Inspection window's content is what clears it). Minimizing or restoring changes its size, so a tiling
  parent re-tiles the siblings after it (`OnChildLayoutChanged`). Closes TODO "Window minimize
  completeness"; drawing was already skipped, so only updates and hit-testing were new.
- **The quest composer is WrapContent.** Its old Fixed popup resized itself to the box plus a
  hard-coded 30 px of chrome. The real chrome is 32 px, so every clamp shrank it 2 px further, down to
  its title bar.

### Layout passes: what a move, a scroll and a close cost (2026-11-11)

From a review of UIEngine for frame rate. Tests: `LayoutPassEfficiencyTests`.
- **A move arranges, it does not measure.** `SetRelativePosition` does nothing for the position the
  element already has, and otherwise arranges the subtree and tells the parent
  (`OnChildLayoutChanged`). It measures only when the move changed the space offered to the element
  (`OfferedAvailableSize`): a child of a parent that doesn't scroll is offered what is left past its
  position, so moving it can still clamp it. A root and a scrolling parent's child never re-measure
  on a move. Before, a window drag measured the whole window every held frame, mouse moving or not.
  - `SetSize` is still the way to force a re-measure after a chrome setter.
- **Wrapped text is kept** (`TextWindow._wrappedText`, `TextBox._wrappedLines`, `_widestLineWidth`,
  `Window._titleTextSize`) until the text, font or width changes, so a measure that changes none of
  them wraps and measures nothing. `TextBox` keeps `_lineSpans` with the wrap that filled it.
- **A scroll range that leaves the offset where it is arranges nothing.** `SetMaxScrollOffset`
  recalculates only the scrollbar rectangles then; `ScrollBy` returns when the clamped offset is
  unchanged. Before, every measure of a scrolling element arranged its subtree part-way through the
  measure, once a settle pass, nested scrollers multiplying it.
- **Closing several children lays the parent out once.** `ElementPoolService.CloseAllChildren` pools
  each child and takes it out of the parent's list in the same step
  (`Element.DetachChildWithoutLayout`), then tells the parent once (`OnChildrenDetached`), in a
  `finally` so a throw part-way still reports what left. A parent that is itself closing is not laid
  out at all. The pool's reset hides an element with `HideForPool`, which tells no parent: the
  `IsVisible` setter used to lay the parent out a second time for every child closed.
  - No child can be left behind: a child is detached exactly when it was pooled by this call or is
    already in the pool, and the pooled set still stops a second return.
- **A scrolling element draws only the children inside its clip** (`Element.DrawsWithin`: the child's
  rectangle grown by an exterior glow's reach). Anything a child draws further outside its own
  rectangle than that is not drawn while the child itself is out of view.
- **Ink centres are found by reference first** (`FontStashTextMeasurer`: 256 slots by object
  identity, then the dictionary by content) and the dictionary is emptied at
  `MaximumKeptInkCenters`, since centred text that keeps changing was kept for the session.
- **Not changed:** `Element.TreeVersion` is still one process-wide counter, so any child added,
  removed, shown or hidden anywhere re-tests what is under a still cursor. Narrowing it to changes
  under the cursor needs the cursor's position inside the element tree.

### UIEngine duplicates folded together (2026-11-11)

From the same review.
- **`Element.Enabled`** is on every element, true from each `Build`. `Element` does nothing with it:
  each element decides what disabled means. `Button`, `Toggle` and `TextBox` behave as they did
  (greyed, never hit-tested); no other element reads it yet.
- **One glow type, held twice** (`ElementGlow`: on/off, colour, mode, animation, pulse clock, `Draw`):
  the border glow and the overlay glow. `Element`'s `SetGlow`/`SetOverlayGlow` surface is unchanged.
- **`Viewport` and `CameraTransform` are gone.** `ContentDrawOrigin` is the content rectangle's corner
  less the scroll, which is all either was read for.
- **One walk into the children** (`Element.HitTestInsideChrome`): the resize band asks it for a
  scrollbar instead of a second walk (`TryHitTestScrollbar`, removed). The band now gives way only to
  a scrollbar that is the topmost thing there, not one under a covering sibling.
- **Walking up the parents** is `Element.FirstSelfOrAncestor(state, matches)` and
  `Element.RootElement`. `OfferMouseWheel`, `TryDispatchDoubleClick` and `FindDropTarget` keep their
  own loops: each stops for two different reasons or returns something other than the element.
- **`Element.ScrollIntoView(top, bottom, pinnedTopHeight)`** is what `Dropdown` and `ListView` each
  had a copy of.
- **`PopupOwnership`** is the owner-checked show and hide the tooltip, the cursor's held message and
  the cursor's label each need.
- **`CursorTextContent` is everything written at the cursor**: the brief message, the held message
  (`ShowPersistent(owner, text)` / `HidePersistent(owner)`, now owner-checked) and the label above
  the cursor (`ShowLabel` / `HideLabel`, which was `CursorLabelContent`). One User-tier window hosts
  it, not two. A brief message is drawn over a held one while it lasts, then the held one returns; neither ends
  the other.
- **`TooltipRowBlock`** is the rows a tooltip shows with what was measured from them; `Tooltip` and
  `TooltipRowsElement` each hold one. A row of one text widens the popup up to its limit, then wraps inside it.
- **`SeparatorBar` is `TextDivider.ConfigureAsLine`**: a divider with no label is one unbroken line.
- **A solid rectangle is `FillRectangle` on the draw target.** `ISpriteDrawTarget` has
  `FillRectangle(rectangle, colour, style)` and a turned form for lines; `SpriteEffectBatch` brings
  its own white texel. No helper takes a `Texture2D unitRectangle`, `UiRenderService.UnitRectangle`
  is gone and a host no longer makes the texture. Every static drawing helper takes any
  `ISpriteDrawTarget` (`BorderRenderer`, `ResourceBarRenderer`, `SparklineRenderer`, `CrossRenderer`,
  `BorderedBoxRenderer`, `GridSquareRenderer`, `MenuModeDimRenderer` took the batch itself).
- **Left as they are, on purpose:**
  - **Title buttons stay a list of their own on `Window`.** As children they would sit in the content
    area: scrolled, clipped, counted in the scroll range and a WrapContent size, tiled, and closed by
    every `CloseAllChildren(host)` that rebuilds content. Exempting them from all of that is what the
    separate list already is.
  - **Two centring rules.** A glyph in a box is centred on its ink (`GetCenteredPosition`); text read
    as a line is centred on the font's line height so its baseline holds whatever it says
    (`GetLineCenteredPosition`, which the bar value text now shares with the left and right rules).
  - **`TextSizeCache` and the measurer's ink centres.** A site that owns state keeps one size beside
    it (the `KeyedCache` rule); `LabelRenderer.DrawCentered` is static with nowhere to keep one, so
    its answers live on the font's measurer.

### Tall sprites, wall faces and tops, and the sprite manifest

Sprites that reach above and beside their tile, walls drawn as a face plus a top that join their neighbours,
turned/flipped/tinted cells, and the builder that authors all of it. Design and research (RimWorld, Stardew,
RPG Maker, Godot, Unity, Tiled, LDtk) are in `PLAN-tall-sprites-and-wall-tops.md`.

**The row walk** (`Presentation.MapRendering.MapDrawOrder`, a pure planner `MapRenderer` draws).
- **One walk for every projection** (2026-12-22): cells are bucketed by band (`ITileProjection.DrawBandOf`, in 3/4 the
  row); within a band what lies on the floor comes first, then what stands, back to front by `DepthOf` its ground. The
  row rules below are what that gives in 3/4.
- Rows top to bottom, each left to right. Anything that stands up is drawn in the row of the lowest tile
  of its footprint, so a later row overlaps an earlier one and never the reverse: a goblin south of the
  player draws over the player's feet, the player's head over the row above. The order is chosen for what
  overlaps what -- row-major and column-major measured the same.
- Anchors: Blocking and Phasing occupants from the bottom-left tile of their footprint (a multi-tile
  Phasing entity draws once). A corpse lies on the floor and keeps its top-left anchor, so it draws ahead of
  anything standing on its lower tiles. The Tiny sub-grid is single-tile.
- Overscan: the projection's reach box (`SpriteReachBox`, 3/4: 2 rows below the grid and 2 columns either side,
  `TileOverscan.Reaching`), so something anchored just outside still draws the part that reaches in. Tiny occupants
  are only planned inside the grid.
- A wall's live pieces (below) are drawn at the start of their wall's row, ahead of that row's occupants.
- Clicks pick the drawn sprite ("Picking by the drawn sprite, outlines, silhouettes and item labels").
- A moving entity, once walking animations exist, must draw in the bucket of its lower visual row (its
  destination moving south, its origin moving north), or it pops between rows mid-step.

**The reach box and the Huge cap.**
- Everything an entity draws stays inside 2 rows above and 2 columns either side of its anchor tile, and
  nothing below its own tile -- the overscan's size. It is a rule content follows, not a number that grows
  to fit content: manifest load refuses an entry outside it at 1x1 (`SpriteReach`), naming the entry and its
  reach; the builder refuses it at Save with the same message.
- Huge (3x3) fills the box, so no footprint is larger: `ResolvedBlueprint.RequireFootprintWithinCap`, at
  `BlueprintRegistry.Resolve` and `EntityFactory.Spawn`. Anything bigger is built from pieces (TODO
  "Composite buildings").

**Placement** (`SpritePlacementMath`).
- Art decides how big a sprite draws: a manifest entry's `PixelsPerTile` and pivot (default bottom-centre).
  The pivot lands on the footprint's bottom-centre; a larger footprint scales the 1x1 placement per axis
  (2x2 doubles it, 1x2 doubles only its height). A sprite that scaling carries out of the reach box is
  shrunk uniformly about its pivot until it fits -- never clipped. No `PixelsPerTile` stretches to the
  footprint, as before.
- Placement is on the entry, not the cell: every option of an entry shares one canvas layout. It rides on
  `SpriteView.Placement` (Presentation), resolved from the entry for every sprite, a per-instance
  `SpriteComponent` override included. Only the map reads it -- icons always fill their cells.
- The health bar and charging badge sit at the drawn sprite's top (never lower than the footprint's); the
  loot badge and dodge glow stay on the footprint.

**Walls are one entry with two parts.**
- A wall's manifest entry is its face (its own cells, a `Horizontal` set: standalone, left end, right end,
  middle) and `Top` (a `SpriteManifestPart`, a 16-slot `Cardinal` set). One name pairs them, so
  `TerrainDefinition.SpriteName` is all a wall needs.
- The face's height is its placement (a 16x32 face at 16 px per tile is two rows); the top sits on the tile
  above the face's highest row (`SpriteManifestPart.HeightRows`), whether or not that tile draws a face.
  Face + top must fit three rows -- the top is checked raised by the face's height.
- Under a top, a face shows only where the tile south of it isn't a wall, so thick walls read as tops with
  one face row. A wall with no top (glyph-only, a mod's) draws its face on every tile, as walls always did.

**Static versus live** (`MapWallPlan`, a pure planner).
- A face or top whose picture touches only walls and off-map tiles can't hide anything standing, so it goes
  into the cached terrain image -- faces first, then tops. One over a tile something can stand on is an
  overhang: drawn live, in its wall's row, so it covers whoever stands behind and is covered by whoever
  stands in front. A one-row face is always cached.
- The overhang list is rebuilt exactly when the cached image is, so it has the cache's invalidation and
  nothing new to keep in sync. Streaming invalidates for areas up to the overscan plus one tile outside the
  grid (`MapRenderer.TouchesDrawnArea`).
- Overhangs over the player's drawn sprite -- and the inspected entity's, in Detail or Admin inspection --
  draw at 0.7 alpha (`OverhangFade`), instantly. 0.4 read as too faint in game.
- So do overhangs around the player (only the player): their one rectangle is their footprint grown by a tile
  on every side, joined with their drawn sprite (`OverhangFade.PlayerRectangle`), so a one-tile entrance
  through a two-tile-tall wall shows where its floor is. A cached piece never fades, which is fine: it covers only walls.

**Joining** (the group is Game's, the mask Presentation's: `MapTerrainCells`).
- A top's piece comes from the wall's four neighbours (north 1, east 2, south 4, west 8), a face's from left
  and right (east 1, west 2). A neighbour joins when it is a structure in the same link group
  (`TerrainRegistry.GetLinkGroup`: the definition's `LinkGroup`, else its `SpriteName`, else its key,
  interned to an int), or off the loaded map -- so a wall running off the map or into an unloaded
  neighborhood never shows an end cap that would pop. Which structures belong together is content; which
  picture that makes a wall draw is a display rule.
- The mask is computed, never stored: neighbours change after a cell is written, and a stored mask would
  need fixing at every structure write. It is worked out only when the cached image is rebuilt, from the
  copied cell buffer. Read from the wall's own neighbours, not the tile its top is drawn on.
- An empty slot falls back (`SpriteLinks.CellIndexFor`): a face to its standalone piece (the one required
  piece), a top to its fully joined one.
- Variant sets (`SpriteLinks.SetIndexFor`): with no chances saved, the cell's seed modulo the larger set
  count picks the variant, and each part wraps it by its own set count. A linked part may give each set a
  chance in whole percent (`VariantWeights`, adding up to 100, checked at load and refused at the builder's
  Save); a type with any chances reduces the seed to a percentile (0..99) instead, and each part maps it
  through its own cumulative chances. Face and top read the same seed, so matching chances pick matching
  sets.

**Variants are seeds, not rolls.** A cell's look is picked from `Game.World.CellSeeds` -- a hash of its
neighborhood's `LayoutSeed`, its position and its store (terrain per `TerrainLayer`, structures per
`MapLayer`) -- computed on read; nothing is stored per cell (the variant bytes were 5 MiB per neighborhood,
~46 MB live at startup). Generation never asks how many pictures a terrain has, so adding art never shifts a
seeded world, and a tile looks the same on every visit and after an admin edit. An entity's variant comes
from its spawn record's seed through the same hash it always had (`SpriteManifestResolver.TryGetForEntity`),
so creatures kept their looks when it moved out of Game.

**Where the map is drawn** (`PLAN-map-renderer-out-of-map-window.md`, `Presentation.MapRendering`).
- `MapRenderer` draws the world through a `TileMapCamera`: the flat fill, the cached terrain image, the row walk
  (with health bars, loot and charging badges and the dodge glow, drawn in the entity's turn so a later row
  covers them), the cached glow. It reads only `IMapViewQuery`, `AuraView`, the camera and the manifest --
  not the World, the store or the bus (`MapWindowArchitectureTests`) -- so the map tab can hand it an authored
  layout. Which entities overhangs fade over is its host's input.
- `MapGameOverlay` draws the player's intent over it (targeting, windup fills and telegraphs, Dodge's hints,
  selection); `MapWindow` hosts both, plus floating text, and owns input, pause and camera follow.
- The cached images key themselves on what they show (`MapImageKey`: scroll, grid, tile size, layer). A stale key
  re-renders in `Update`, and `Draw` refuses an image rendered for another key (it draws the uncached path that
  frame), so no camera move has to invalidate anything; the call-site invalidation it replaced had to be repeated
  at every way of moving the camera. Terrain and aura changes are told: `InvalidateTerrain`/`InvalidateTerrainIn`
  (MapWindow forwards the four terrain events, and drops both images when the map's bounds change) and
  `AuraView.Version`.
- `TileMapCamera` (UIEngine) reads its `ITileMapArea` (the game's `MapViewTileArea` over `IMapViewQuery`: bounds,
  on-map), refreshes its own scroll limits, and owns footprints on screen; following the player is MapWindow's. See
  "Map projection".
- Known, not fixed: map fonts are fixed sizes tuned for 36 px tiles, so at a small tile scale (the Workshop Map tab's,
  9 px; the game has no zoom since the map projection plan) a glyph overflows its tile -- Stone floor's `][` under a
  wall shows as a white mark in the row below (TODO.md "Map glyphs overflow their tiles when zoomed out").

**Where the manifest lives** (`PLAN-sprite-format-and-manifest-out-of-game.md`).
- `SpriteFormat` (root project, no references) holds the format and its rules; Presentation loads the file
  into `SpriteManifestResolver` (`SpriteSheetService.Sprites`); Game only names sprites and hands out seeds,
  and never references the library. Views carry a sprite name and seed (`EntityVisualView`,
  `TerrainVisualView`, `ChargingActionView`), never a picture.
- **One model, edited and loaded, no translation file.** Researched against Unreal (editor-only data stripped
  on cook), Unity (source assets + `.meta`, imported artifacts never checked in; editor-only fields on a
  serialized type cause layout mismatches), Godot (`.import`) and Bevy (asset processor): engines translate
  foreign or heavy formats, and load their own data assets as edited. So fields only a tool reads are allowed
  on the records when they are content the next edit needs (spans, an unfinished set's empty slots); editor
  state (layout, zoom, selection) goes in user settings or a sidecar, never a content file; the runtime shape
  is built in memory at load. The same rule applies to every IDE tab's content.
- A sprite name the manifest lacks draws its glyph and is reported once at startup (`MissingSpriteCheck`,
  `Console.Error`); it is never a build failure, since a mod's trial build can't see the manifest. Built-in
  actions awaiting art: QuickAttack, PowerAttack, Dodge, Wand (`MissingSpriteCheckTests` pins the list).
- A terrain's sprite is its background: there is no colour wash under any tile and no entity background.
  Terrain without a sprite (lava, Holy Ground, stone floor) shows its glyph, if any, on the map's flat fill
  under its aura's glow.
- The terrain image reads an area: `MapTerrainCells` copies the grid plus a margin through
  `IMapViewQuery.CopyCells` once per rebuild and resolves looks per type id. Measured on a seeded 256x160
  map, one rebuild's reads went 0.62 -> 0.34 ms (48x28 grid) and 3.68 -> 2.10 ms (180x100) in Release; the
  benchmark can't see it (its player never moves the camera), so the "Map / Terrain cache rebuild" frame
  cost is for the F3 window.
- Inner corners use the plain piece (4 bits can't see diagonals); the 47-piece blob set is the upgrade path.

**Turns, flips and tints** (per manifest cell).
- `Rotation` (0/90/180/270, clockwise) and `FlipHorizontal`/`FlipVertical`, applied flip first, then turn --
  the order `SpriteBatch` applies `SpriteEffects` and rotation in, so they pass straight through
  (`TransformedDrawArguments`). Quarter turns need a square cell. Both flips are written as a 180 turn.
- `Tint` (`#RRGGBB`/`#RRGGBBAA`) is multiplied into whatever tint the sprite draws with. An option's cells
  share one; a linked set's tint is per variant set, written onto each of its cells, so the game reads one
  per cell. Icons read turns and tints too (`SpriteManifestResolver.TryGetFirst`).

**The manifest file and the builder.**
- Everything new is omitted when unset, so an untouched entry re-saves byte for byte; the builder replaces
  an edited entry where it stands. Unfinished linked sets save with `null` empty slots and load; cells that
  don't fit their part's span are marked, not refused. The builder writes each part's span as authoring
  state the game ignores.
- The builder references `SpriteFormat` and nothing else: the same records, JSON, reach check and message,
  placement and link masks the game loads with, and Save runs the game's own load check last. Link groups
  are not in the manifest (they are `TerrainDefinition.LinkGroup`); an old file's `LinkGroup` is dropped.
- `Tests/EngineTests/SpriteManifestFormat` parses the checked-in `Definitions/Master/Sprites.jsonl` and
  re-serializes it byte for byte.

### Isometric view and the Stone Crypt tiles (2026-12-22)

Part 4 of the isometric overhaul (`PLAN-isometric-stone-crypt.md`): the game draws in isometric, with painted 128-pixel
art. This is the map of it; each piece has its own entry where one is named.

- **The view.** `IsometricProjection`, 2:1: tile (x, y) is drawn at ((x - y) w/2, (x + y) w/4) for a diamond `w` pixels
  wide. `GameMapView` picks it and the scale: 64, or 128 for a run with `--map-tile-scale=128` (a field in the Debug
  tab's launch options).
- **Neither view knows of the other.** 3/4 does everything isometric does: sprite picking, outlines, silhouettes, slides,
  the camera follow, cut walls, unexplored walls kept hidden, hung torches. What differs is asked of the projection as a
  fact (`DepthOf`, `IsInFrontOf`, `UprightSpritesFillTheirGround`, `WallStyle`, `WholePixelScaleStep`), never "is it
  isometric". The one thing 3/4 lacks is art: an `Edges` wall draws its glyph there. Tests that check a feature run in
  both views (`MapEntityPickerTests`, `MapEntityMotionTests`, `TileMapCameraFollowTests`, `MapWindowProjectionTests`;
  `IsometricWallDrawTests` beside `ThreeQuarterWallDrawTests`).
- **Order.** A band is x + y. `MapDrawOrder` reads the occupied cells once, buckets them by band, and within a band draws
  what lies on the floor first and the rest by the depth of its ground, fractions included. 3/4 uses the same walk.
- **Placement.** `SpritePlacementFrame.Isometric`: tile widths across and tile heights down. A sprite's pivot stands on
  the centre of its footprint, not the south corner the art was made for, so feet are in the middle of the diamond; a
  larger footprint scales it by (columns + rows) / 2. `PixelsPerTile` counts source pixels per tile **width**: 128 for the
  painted art, 32 for Pixel Crawler creatures. The reach box is 8 tile heights above, 2 tile widths beside, 0 below.
- **Floors** are 128 x 64 pictures with no pivot, laid flat over the diamond in the cached terrain image.
- **Light.** An upright sprite reads the light at one point, the ground it stands on, and never an aura's glow ("Aura look")
  (`SpriteDrawStyle.GroundPoint`), since a tall picture crosses several tiles' ground and would be striped. What lies flat
  reads them per pixel.
- **A sheet is decoded once.** `SpriteSheetService` decodes the PNG on the processor, takes the painted pixels
  (`SpritePaintMask`, a bit each, which the picker's boxes are worked out from) and uploads the texture. Nothing is read
  back from the graphics card, which stalled a frame. (Its file is read again only to make an icon's small copy: "Icons in
  text".)
- **Smooth sheets.** A sheet's `Smooth` (`"sm"`) loads it with mipmaps (`SmoothTextures`, premultiplied), and the batch
  samples a mipmapped texture linearly. Pixel art stays point-sampled.
- **The rest:** "Isometric walls", "Sprite packs and what a build copies", "Steps slide and the camera follows",
  "Picking by the drawn sprite, outlines, silhouettes and item labels" and "The Workshop in isometric".
- **Measured** (Release, seed 1, frames 600-3600; ms/frame) against the build saved before part 4
  (`baseline-build-release-pre-isometric`):

  | | Before | After |
  |---|---|---|
  | Headless A/B, 3 runs each, `EcsContext.Update` | 1.306 | 1.252 |
  | Walking, `Draw.Base.MapWindow` | 0.208-0.234 | 0.410-0.441 |
  | Walking, `Shell.Draw` | 0.289-0.322 | 0.496-0.530 |
  | Walking, `Update.Base.MapWindow` | 0.014-0.016 | 0.050-0.051 |
  | Panning, `Draw.Base.MapWindow` | 0.167-0.177 | 0.281-0.285 |
  | Panning, `Shell.Draw` | 0.230-0.244 | 0.347-0.353 |
  | Panning, `Update.Base.MapWindow` | 0.098-0.105 | 0.142-0.143 |
  | Worst simulation frame, windowed | 13.3-18.5 | 8.5-8.7 |

  The worlds differ (the player was a temporary 3x3 before), so the headless rows show only that nothing got slower.
  The map costs about 0.25 ms/frame more while walking and 0.15 while panning, about 1.5% of a frame at 60. It is past
  noise and accepted. Timers around each part of the draw named: planning the order (0.06, looking up each occupant, not
  scanning tiles), the wall slabs, the creatures, floating text and the overlay. More tiles are in view, walls are
  drawn live, and the camera's easing rebuilds the images more often. At 128 pixels a tile the walk's map draw is 0.29.
- **Saved while measuring:** floating text is skipped by where it is on the screen (`FloatingTextRenderer.IsNearView`:
  the box of tiles around an isometric view is mostly off it); walls whose pictures all lie off the view are dropped
  whole from the plan (`MapWallPlan.KeepWallsReaching`); whether a slab's tiles are explored no longer works out their
  light (`IMapSight.IsExplored`); the pointer's pick plans only entities (`MapDrawOrder.PlanEntities`). Reading the
  occupied cells row by row over the diamond, not its box, was tried and saved nothing.
- **The "slow state" is the machine's.** Some windowed runs read 20-100% high on every row, the simulation's included.
  The build from before part 4 does it too, so compare only runs interleaved in one sitting.
- **Left out, each a TODO:** animation ("Walking and action animations", "Animation primitives"), floor transitions
  ("Autotiling with terrain sets"), "Chests that show whether they are open or empty", "Decorative fixtures", "Doors that
  open and close", and "Isometric characters".

### Isometric walls (2026-12-22)

A wall is still a whole cell. In isometric it is drawn as thin slabs standing just inside its open sides, the Stone Crypt
pack's own scheme, which the Gothic Crypt walls the game draws follow (`PLAN-isometric-stone-crypt.md`, Decision 5 and Phase 4).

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

### Sprite packs and what a build copies (2026-12-22)

- **Whole packs are registered,** used or not, so the Workshop can point anything at them: about 1,800 sheets, one PNG each.
  A texture is loaded the first time something draws it, so an unused sheet costs only its record.
- **A build copies only the sheets `Sheets.jsonl` registers** (`Content.csproj` reads the table), with each pack's licence.
  The packs hold about five times as much on disk. A sheet registered in the Workshop is copied by the next build.
- **`gothic-crypt-walls`** is ours, cut from the Gothic Crypt pack's two straight walls and its pillar; its low pieces are
  the same slabs with the middle taken out.
- **`ContentTableLines` reads each line's Guid once.** It used to parse every line to find one record, so opening a table of
  1,800 records parsed about three million.
- `Spritesheets/LICENSES.md` lists every pack, its terms and its credit line.
- **The art is local-only** (`.gitignore`, `Content/Spritesheets/`): the paid packs forbid sharing their files. A
  checkout without the folder still builds (`Content.csproj` copies only the registered sheets that are on disk), passes
  its tests (the two that measure the art itself are inconclusive) and draws glyphs. A map visual whose sheet can't be
  loaded draws its glyph (`MapRenderer.DrawVisual`), as does an isometric wall, which otherwise stands only as slabs
  (`HasDrawableSlabs`).
- **Merging sheets into larger ones isn't worth it yet** (measured 2026-12-22, Release, camera panning). Sprites break
  into about 70 draw calls a flush. With every one forced onto a single texture, the most merging could save, a flush
  took 25 µs instead of 48: about 0.07 ms a frame at the roughly three flushes a frame there were then. That is processor time; the graphics
  card's wasn't measured. If it ever matters, pack the sheets automatically at build or load, never by hand: the
  Workshop edits them one file at a time.
- **The Workshop's inspector shows a sprite at the size the game draws it** (`SpriteGameScale`): the sheet opens at that
  zoom, and a cell's tile is never drawn larger. The wheel still zooms, 0.125x to 16x.

### Steps slide and the camera follows (2026-12-22)

- **Presentation only.** Game moves a whole tile at once and every rule reads the tile. `MapEntityMotion`
  (`MapViewState.EntityMotion`, updated first thing in `MapWindow.Update`) draws a one-tile step as a slide over the
  step's whole movement cooldown, however long wounded legs make it, so steps taken back to back are one steady movement. A cooldown that changes on the way changes the rest of the slide, never the drawn
  position. Its time is simulation frames, so a pause holds every slide and it finishes on resume.
- **The feed** is `GameViews.EntityStepView` over the frame's moves. `FrameEventBuffer` keeps the finished frame's items
  (`LastFrameItemSpan`) by swapping two lists as it clears, because Presentation reads after the simulation's frame is
  over. Both lists are kept the same capacity, so once warm nothing allocates.
- **A dodge slides `DodgeSpeedup` (2.5) times as fast as a step** of its length. Only the dodge's own step does
  (`IEntityStepView.IsDodgeStep`, from `DodgingComponent.StartedAtFrame`): an ordinary step inside its half-second window
  keeps its own speed. What a dodge owes from the step it cancelled isn't counted. A step taken mid-slide, as a dodge can be, slides on from where its entity is drawn.
- **Not slid:** a move of any length but one tile, a step whose old or new tile the player doesn't see, one far outside
  the view, and a one-tile teleport by something free to act (it waits no frames). A slide counts
  only while its entity stands on the tile it slid to, so a recycled id or a later move ends it with nobody telling it.
- **What a walk came to do waits for the slide.** A walk to a chest, corpse or shop arrives in Game the frame the player
  stands beside it, but its window opens only once their last step has finished sliding
  (`PlayerMovementController.UpdateArrival`, called right after the slides update), so it holds while paused too. A new
  walk, a WASD press, Escape, any other step or opening something else drops it. A walk into range doesn't wait: it
  uses what it came to use once the player stands there and the action lock is clear, mid-slide or not.
- **What follows the drawn position:** the sprite, bars, badges, the ring (`MapGroundMark.SlideOffset`), flying shadows
  (joined only to shadows moving with them), the drop label, floating text's start, and what fades walls. Washes, the
  path and the hovered-tile outline stay on tiles.
- **Draw order:** in isometric a sliding entity stands at its drawn depth, so two creatures swap only as they pass. What
  lies on the floor under it is moved back to its band (`MapDrawOrder.DrawFloorUnderSliding`), or a corpse on the tile
  ahead would cover its feet until it arrived.
- **Picking** reads the drawn position: see "Picking by the drawn sprite, outlines, silhouettes and item labels".
- **The camera** (`TileMapCameraFollow`, UIEngine, with the game's `TileMapCameraFollowOptions`): `FollowDelaySeconds` (0.2) after the player sets off, then a critically damped
  spring (`EaseSeconds`, 0.3) on the player's drawn position. The pause comes once per walk, not per step (a walk is over
  0.75 s after its last step). A press on the map that started no walk, or a drag over it, holds the camera until its
  release (`PointerState.IsButtonHeld`). `MarginTiles` (2) wins over the pause and the hold. At rest it writes nothing,
  so `--benchmark-camera-pan` moves the camera freely. A move of more than a tile, Home and Admin Mode off snap.
- **Whole pixels.** `TileMapCamera.CenterOn(Vector2)` rounds its sub-tile shift so the map doesn't shimmer, and
  `TileOffsetOnScreen` rounds a slide together with that shift: rounded apart, a walking player flickered by a pixel.
- Tests: `MapEntityMotionTests`, `TileMapCameraFollowTests`, `MapDrawOrderTests`, `MapWindowTests`.

### Picking by the drawn sprite, outlines, silhouettes and item labels (2026-12-22)

- **One picker.** `IMapEntityPicker` (`MapViewState.EntityPicker`, set by `MapWindow` from its renderer) answers which
  entity is drawn under the pointer. `MapEntityPicker` plans the renderer's own draw order (`MapDrawOrder`) over the few
  tiles whose occupants could reach the pointer (`TileMapCamera.FillRegionAround` with the reach box) and takes the last
  drawn one under it. Drawing and picking share `MapEntityLayout` (look, wall mount, footprint, sprite rectangle), so
  they can't disagree. Walls are never picked, nor anything the player doesn't see.
- **What counts as under it:** the box around the sprite's opaque pixels (`SpriteSheetService.PaintedArea`, worked
  out once per cell from the sheet's `SpritePaintMask` and kept; alpha under 48 is ignored so a soft shadow doesn't widen it); a glyph by its
  footprint's ground; a Tiny one by its cell of the tile's sub-grid.
- **What each reader may pick** (`MapPickTarget`): a press, a hold and the hover outline never the player, who would
  otherwise block clicks on the ground behind them; Ctrl+click, the context menu and Target mode anything; a drop only
  what would take it (`FindDropReceiverAt`).
- **Two tiles.** `MapPointerHit.Tile` is the picked entity's tile nearest the pointer, `GroundTile` the tile of ground. A
  sprite at the map's edge is picked where it reaches over ground that is off the map; its `GroundTile` is then its own.
  Walking, Force Move, Ground-mode aiming, "Walk here" and Admin Mode's tile options use the ground.
- **Target mode marks what was pointed at.** The picked entity goes to Game (`TargetResolution.Select`'s
  `pointedAtEntityId`), which marks it before any other on the tile, if it may be marked there. A walk into range
  passes the entity it followed.
- **The hovered outline** is a ground mark (`MapWindow.AddHoveredMark`): round the picked footprint, else the tile, never
  an unexplored one, none while dragging.
- **The silhouette** (`MapRenderer.DrawSilhouetteIfCovered`, `SpriteDrawMode.Silhouette`): the player and the inspected
  entity are drawn again flat at 35% after the row walk, only while another sprite or a tall wall in front covers them.
  Always drawing it would tint them in the open.
  - **Only the hidden part is tinted** (2026-12-25): what covers them is drawn first into the stencil
    (`SpriteDrawMode.SilhouetteMask`, no colour, alpha under 48 left out as in picking), and the silhouette shows only
    there. A mask starts with the first such draw after any other. Hosts ask for
    `SpriteEffectBatch.DepthStencilFormat`; without a stencil the whole silhouette shows.
- **Item labels** (`MapItemLabels`, while Left Alt is held): piles, corpses and opened chests
  (`IMapViewQuery.HasBeenOpened`) holding something. An unopened chest has none: what it holds isn't known. The first
  item and count, then "+N more". Placed from the bottom of the screen up, each pushed up until clear. A label is hit
  before any sprite. A corpse whose loot is reserved is labelled too; the click says why it won't open.
- **T switches the targeting mode**, a plain `KeyPressInputHandler`, so typing holds it back.
- Tests: `MapEntityPickerTests`, `SpriteOpaquePartsTests`, `MapItemLabelsTests`, `TargetingModeSwitchTests`,
  `TargetResolutionTests`.

### The Workshop in isometric (2026-12-22)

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

### Map projection (2026-12-15)

Part 1 of the isometric overhaul (`PLAN-map-projection.md`): the 3/4 view behind a seam, so Cadence can draw a tile
map in 3/4 or isometric and the game picks one. Nothing the player sees changed.

- **The seam is `ITileProjection`** (UIEngine `TileMaps`): tile to screen as an affine `TileScreenTransform`, a
  footprint's place on screen (`TileFootprintScreen`: corner, size, ground anchor, ground row), the tiles a view
  shows (`FillVisibleRegion` into a `TileRegion`, rows of tiles, with a `TileOverscan` past each edge), the draw band
  a tile is drawn in (`DrawBandOf`, in 3/4 its row), which tile anchors a footprint, the grid step for a
  `ScreenDirection`, scroll limits, and the reach box (`SpriteReachBox`, SpriteFormat). `ThreeQuarterProjection` is
  today's view; `TileProjectionConformanceTests` hold any projection to the shared rules (a stretched 3/4 stands in
  for a second one until part 4).
- **The game chooses once.** `GameMapView` holds the projection, the tile scale (36 px) and the reach box; it is the
  only code that names a concrete projection (`MapProjectionArchitectureTests`, reading the engine's and the game's
  source for every concrete `ITileProjection` UIEngine holds). The Workshop's map, sprite previews and manifest
  checks take theirs from it.
- **`TileMapCamera`** replaced `MapCamera` and its zoom levels: a sliding tile scale, a projection that can be
  switched while running (each keeping the centre tile; the game never switches -- it would need about twice the
  sprites, matching in style), footprints on screen, the regions in view and `GridTransform` for the shader.
- **The renderer reads regions and bands, not rectangles.** The terrain image, wall plan, glow texels, overlay
  texels and occupant walk each fill a region; `MapDrawOrder` plans band by band; the reach box is a value carried
  by the manifest (`SpriteManifest.ReachBox`), never a constant. The occupied cells are still read as rows, a 3/4
  band: isometric needs another walk (part 4).
- **The shader takes an affine transform** (`SpriteEffectTileTransform`, two rows): the glow and the tile overlay
  map a draw position to tile coordinates whatever the grid's axes, and the overlay gets each tile's screen size for
  a fill's rise and a ring's depth. `MapTileLayerCache` sizes its image from the region's screen bounds.
- **Keys name screen directions**: WASD and Dodge's keys are `ScreenDirection`s the projection turns into steps
  (`ScreenDirectionSteps.StepOf`).
- **Tests.** Phase 0 recorded every draw of five scenes at three camera settings and held each phase to them,
  equal draw for draw. They are now rules (`MapRendererDrawRuleTests`): floors cover the view and come first, faces
  and tops sit on their walls, occupants stand on their footprints with their marks after them, what stands in front
  covers and fades, shadows lie on the tiles a flyer covers, ground marks lie under what stands -- read through the
  camera at every setting, so new art doesn't break them (a rule was checked by drawing the marks last: it failed).
  Only the camera geometry (`MapCameraGeometryRecordedTests`: transforms, the texel each point reads, hits) is still
  recorded exactly.
- **Measured** (Release, seed 1, frames 600-3600; ms/frame), against the saved build of the code before the plan
  (`baseline-build-release-pre-projection`), back to back in one sitting:

  | | Baseline | After |
  |---|---|---|
  | Headless A/B (3 interleaved runs each), `EcsContext.Update` | 1.461 | 1.442 (same world fingerprint) |
  | Windowed (2 interleaved runs each), `Draw.Base.MapWindow` | 0.259, 0.270 | 0.257, 0.259 |
  | Windowed, `Draw.GameLoop.Shell.Draw` | 0.329, 0.342 | 0.325, 0.326 |
  | Windowed, `Update.Base.MapWindow` | 0.014, 0.014 | 0.016, 0.015 |

  No row past noise. The benchmark's camera never moves, so `--benchmark-camera-pan` (GameShell) was added: the
  camera steps a tile diagonally every 6 frames, back and forth, and the images rebuild as they do while the player
  runs -- `Update.Base.MapWindow` 0.100-0.117 ms/frame and the map's draw unchanged. The baseline can't take it, so
  it has no before; it is the figure for part 4 to hold to. The per-pixel shader cost shows only in the whole frame,
  which moved with the machine (every row, the simulation included, swung up to 10% between runs of one build).

### Field of view and darkness (2026-12-16)

Part 2 of the isometric overhaul (`PLAN-field-of-view-and-darkness.md`): the player sees only what is in view and lit,
remembers what they have seen, and walls stop light and every aura. The dungeon is dark by default.

- **One sight rule.** `Engine.Tiles.LineOfSight` (a digital line crossing no wall and no diagonal step between
  corner-touching walls) answers a pair (`IsVisible`, `IsVisibleFromFootprint`) and an area
  (`ComputeVisibleFromFootprint` into a `TileVisibility`, a bit per tile of a rectangle), and the two always agree.
  - **Footprints of any size:** only the edge columns and rows facing each quadrant are swept: 8 sweeps for 1x1, 40
    for 3x3, growing with the edges, not the area.
  - **Walls are read as bits:** `Map.BlocksSight` reads a bit per cell (`MapNeighborhood.SightBlockingBits`, built
    with the layout on the worker that planned it -- `NeighborhoodLayout.BuildSightBlockingBits`, else when first asked --
    and kept by `SetStructure`): building them on the main thread was a 3-million-cell pass in the frame a neighborhood
    loaded.
- **The player's sight** (`Game.Modules.Sight`: `SightModule`, `PlayerSight` on the context, `SightSystem`, `SightView`):
  - **When it is recomputed:** only when the player's position, footprint, `World.SightVersion` or the light over the
    view changes. A frame where nothing did costs well under a microsecond.
  - **Range:** radius 32 tiles, swept only as far as anything is lit (`LightField.LitReachFrom`).
  - **What counts:** a tile is seen when it is in view and lit to `SeenLightLevel` (0.1, `LightField.DefaultSeenLightLevel`;
    an instance value on the field, read through `SightView`/`IMapSight.SeenLightLevel`, never a static, so it can become
    a setting). Explored means seen once, kept per neighborhood for the session. Flying shares Ground's sight;
    Underground is its own.
  - **A wall shows the light on the player's side** (`PlayerSight.LightTileOf`): its level and colour are the brightest
    open tile beside it in view, never its own, which sources on both sides reach. A torch behind a wall once lit its
    face, and the floor in front filtered toward that brighter texel.
- **Walls stop every aura**, its effects, glow and light alike: a source reaches the tiles of its Manhattan diamond it
  can see from its tile.
  - **Field sources** sweep on every raise and removal; the sweeps are not kept, since one at size 4 costs
    microseconds.
  - **Terrain loaded in bulk** (the first scan, a neighborhood loading) sweeps no source whose eight surrounding tiles all
    radiate the aura with at least its power and size (`AuraField.AddLoadedTerrainSource`): any line of sight out of it
    goes through one of them, which sees the rest of the line from nearer, so it holds no cell but its own. Four cardinal
    tiles are not enough: from size 11 a tile can be seen through a diagonal one alone. It helps lava in pools; lava
    scattered in single tiles, and torches, are swept as before. **Light never uses it** (`LightField`): light adds, so
    every source counts. A single tile that changes is always swept.
  - **When walls change:** a wall written or removed (`StructureChangedEvent`) clears and raises again everything one
    reach around it (`AuraField.ReachChangedAroundWall` exposes whoever an opened wall lets in). A neighborhood
    populated raises again the sources standing within their reach outside its edges, since off the map blocked sight
    until it loaded; loading only opens sight, so nothing is cleared.
  - **A removal raises its cells again** only from the sources that would beat what they now hold, asking sight pair
    by pair while those cells are fewer than the source's size (`AuraGrid.RaiseCells`), so ending a ring of lava doesn't
    sweep every lava tile around each one it takes out.
  - **Pulse sources** check each target they find (`AuraSystem.DistanceToSeenFootprint`). One sweep per pulse instead
    was measured at +117% and rejected.
  - **Moves** take a source out and put it back whole, since a tile in both diamonds may be seen from one place and
    not the other.
- **Light is an aura property** (`AuraDefinition.EmitsLight`, `"li"`): Lava, Torch Light, Lantern and Crawler's Light
  (power 4, size 4, no glow, on the `Player` blueprint) emit it, so every way to place an aura places light.
  - **`LightField`** works light out only over the player's view. Light adds and caps at full (`FullLightPower` 8),
    and its colour is the sources' glow colours weighted by what each gives; an aura's effects still use strongest
    wins. How it fades and how far past the aura it reaches: "Aura look".
  - **The light's colour is blended in Game**, the one exception to "Game reports power, never a colour blend"
    (`AuraGlowBlend` mixes auras' glows in Presentation). Light is a hot path: the field keeps a power-weighted colour sum
    per tile, changed source by source as light comes and goes, so a tile's colour is one division. Blending in
    Presentation would need every source's share of every tile handed out and summed again each rebuild. The colour
    decides nothing in play (seeing reads the level alone). `LightField.LightAt` reads level and colour in one look
    (`LightSample`), and `PlayerSight.TryGetSeenLight` answers seen, level and colour from it, so the light texture reads
    the field once per tile.
  - **Two layers:** standing light (terrain and field sources), gathered again only when the region, walls or
    a light-emitting field source near it change (`AuraField.SourceReachChanged`), never for another aura or a source
    far away; the region is the view plus 16 tiles each side, moved only when the view leaves it, so a step lays
    the standing light out no more (the moving light is kept for the view alone: over the margin it cost the aura
    stress run 82% more in `SightSystem`); and moving light (pulse carriers), changed source by source. Before moving light was
    incremental, the aura stress run spent 1.86 ms a frame in `SightSystem`.
  - **Ambient light:** `SightModule.AmbientLight` (default 0) is added everywhere.
  - **Wall torches:** ten `WallTorch` fixtures (non-blocking, Torch Light 8/5) light the starting area from the floor
    in front of its walls.
- **Drawing the dark** (Presentation and the sprite effect):
  - **The light texture:** `MapLightTexels` holds one texel per tile: the light's colour times its level for a seen
    tile (35% to full brightness, tinted 30% toward the light), a 22% grey for a remembered one, and black for
    unexplored.
  - **The shader:** it reads the light texture through the glow's transform (sampler s3) for draws flagged
    `SpriteDrawStyle.LitByLight`. Only the map's world draws set the flag, so windows and the cues over the map
    (health bars, badges, rings) never darken.
  - **No bleeding:** the shader reads the draw's own tile first and filters only when that tile is fully seen, so light
    never bleeds through a wall.
  - **Cached images** are drawn unlit and lit as they are put on screen. A light aura draws no glow, since its light
    tints the floor instead (its edge, when it does something, is drawn as any aura's), and flying shadows scale by the light under them.
- **What the player can't see can't be read** (Decision 10):
  - **One sight object for what is shown:** `MapViewState.Sight` (an `IMapSight`) is asked by the renderer, the map
    window's pointer hit (selection, double-click, context menu), the overlay's rings, the inspector and floating text.
    Flying shadows and churned ground are drawn only on seen tiles.
  - **Rules are Game's:** what acts only on what is seen asks Game's `IEntitySight` (`PlayerSight.Sees`: the player by
    their sight, anyone else everything), never Presentation. Target mode's mark (`TargetResolution`, given the sight at
    construction) and which container takes a drop (`DropReceivers`, shared by `ItemDrops` and
    `IMapViewQuery.FindDropReceiverAt`, which takes the tile and reads its occupants itself) both do, so the armed drop
    hover and a drag show Game's decision and a drop never lands in a container the preview didn't show.
  - **Floating text** asks the sight when a text is released, in `Update` after the frame's `SightSystem`, never as
    its event is published mid-frame against the frame before's sight.
  - **Target mode** marks only what the player sees: `TargetingView.Select`/`MarkingPriorityAt` take the viewer's id and
    Game asks its sight; an NPC's aim is never limited. The rest of the player's aim shows only what they know too ("The
    player's aim shows only what they know"). A windup is telegraphed when the player sees the creature or
    any tile it will land on (`MapGameOverlay.IsTelegraphSeen`).
  - **The inspector:** an inspected entity out of sight shows "Out of sight" and stays inspected.
  - **Admin Mode** sees everything, fully lit, in Game: `GameLoop` carries the F12 flag to
    `AdminTools.SightAdminCommands.SeesEverything` (`PlayerSight.SeesEverything`), which makes `CanSee` and `Sees`
    true for every entity and `PlayerMapSight` draw everything lit; `IsSeen`, `IsInView` and `IsExplored` keep the
    player's own sight for the inspector's Admin readout.
  - **The rule is held by a test:** `MapReadersAskTheSightArchitectureTests` names every Presentation file that reads
    what stands on the map.
- **The Workshop** draws with `FullMapSight` (everything seen, fully lit). The Map tab's Lighting toggle
  (`AreaLightingSight`) previews an area's own light over its box through `GameSessionInternals.LightPreview` (Flying lit
  as the Ground under it), never a view: its `Refresh` points the session's one `LightField` at the tool's rectangle,
  which would fight `PlayerSight` in a session a player plays. With no player's side, a wall shows the light of the
  brightest open tile beside it (`LightPreview.BrightestLightAt`).
- **The view is swept one tile past the farthest lit tile** (`PlayerSight.SweepRadiusFor`), so the walls bounding the
  light are in view and seen in their neighbour's light.
- **NPCs ignore light** (Decision 13): their sight, darkvision and the rest wait for perception.
- **Measured** (Release, seed 1, frames 600-3600; ms/frame) against `baseline-build-release-pre-sight`, the code before
  the plan, 2026-12-16:

  | | pre-sight | After | |
  |---|---|---|---|
  | Headless A/B (5 interleaved runs each), `EcsContext.Update` | 1.509 | 1.528 | +1.3%, inside the 23% spread that sitting; `SightSystem` 0.004 |
  | Aura stress A/B (5 each), `EcsContext.Update` | 8.085 | 8.768 | +8.5%, inside the 10% target |
  | Aura stress, `AuraSystem` | 5.658 | 6.140 | +8.5%: the per-target sight checks |
  | Aura stress, `SightSystem` | -- | 0.197 | stress creatures carry moving lights; ordinary play carries few |
  | Windowed, camera pan, back to back: `EcsContext.Update` | 1.814 | 1.779 | noise |
  | Windowed, camera pan: `Draw.GameLoop.Shell.Draw` | 0.298 | 0.309 | noise: the shader's light read doesn't show |
  | Windowed, camera pan: `Draw.Base.MapWindow` | 0.233 | 0.229 | unseen occupants aren't drawn |

  - **A step** (sight and light, a 3x3 player, about 54 light sources in reach) costs about 0.24 ms, inside the
    0.3 ms budget.
  - **Worst frames** read higher on the new build in the headless A/B (median 12.8 against 9.9 ms). A gauge run's
    slowest frame (10.9 ms) held no collection and no streaming, so nothing points at the change.
  - **Different worlds:** the two sides simulate different worlds, since walls stopping auras changes fights.

### Pathfinding and click-to-move (2026-12-18)

PLAN-pathfinding-and-click-to-move.md, part 3 of the isometric overhaul: the player moves by the mouse, along a path
that is the step rule repeated.

- **The search is Engine tile math.** `Engine.Tiles.GridPathSearch` is A* over a `GridPathArea` (a rectangle on one
  layer, `Around(start, goal, margin)`) by an `IGridPathRules` struct (`CanStep`, `EntryCost` as a multiplier with
  neutral 1, `CheapestEntryCost`, `IsGoal`, `DistanceToGoal`). It keeps one node record per tile of the area, with
  generation stamps so nothing is cleared between searches, and a binary heap with lazy deletion. It allocates nothing
  once warm. A search that can't reach the goal walks to the expanded tile nearest it. The budget is given at
  construction: the player's is 4096 nodes in a 16-tile margin.
- **The rules are Game's** (`Game.Modules.Movement.Pathing`):
  - **Steps.** `PathRules` allows exactly the steps `MovementCandidates.CanStep` allows, reading only the tiles a step
    enters, since the footprint it stands on is known to be open (`PathRulesTests` holds the two equal over random
    walls, 1x1 to 3x3).
  - **What the walker knows.** The player knows `IExploredTiles` (`PlayerSight`). An unexplored tile is open and
    neutral, and off the map is closed. A Blocking entity that can't move (`PathFixtures`: shrines, chests) on an
    explored tile is a wall, but creatures aren't.
  - **Goals.** `PathGoal` is `Covering(tile)`, `Touching(footprint)` (the Chebyshev-1 reach `ContainerAccess` uses) or
    `AimingAt` (every origin `AimRule.IsAllowedFrom` allows). `TargetResolution.IsAimable` reads the same rule, so a
    walk into range and its confirm can't disagree.
- **Path cost is content**:
  - `"pc"` on terrain and auras, 0.25 to 64 (`PathCosts`), above 1 to avoid and below to seek.
  - A tile costs its floor times every field aura reaching it (`PathCostReader`; pulse sources are left out).
  - A footprint pays its costliest tile when any is above neutral, else its cheapest.
  - The cheapest cost that scales the estimate is the search area's own: a session-wide one (Holy Ground's 0.375)
    made a 3x3 search expand about 30 times the nodes.
  - Force Move is the same rules with every tile neutral.
- **The walk is `PlayerWalk`**, owned by `PlayerCommands`. It is the one writer of the player's turn, and `Flush`
  writes its next step as a held WASD step would.
  - **Targets.** `PlayerWalkTarget` is Tile, Entity (followed as it moves) or Aim (walk into range, then use).
    `MovementComponent.TargetMapPosition` is the destination while walking.
  - **Re-pathing.** A walk is marked stale when a wall or what the player has seen changes on its way, or when a
    costed aura source changes within reach of the path's rectangle. It then makes one check before the next step,
    so several changes at once cost one search.
  - **A creature in the way.** The walk tries one detour, searched with the Blocking creatures within 3 tiles as
    walls. If the detour doesn't help, the walk waits up to 0.5 s and then stops Blocked.
  - **A wall walked into in the dark** is remembered for the rest of the walk and searched around.
  - **What ends a walk.** WASD, a new walk, Escape, a teleport, death, its target gone or its way blocked. No use does
    (since 2026-12-23): it goes on by the movement cooldown, whatever the action lock is doing, and after a dodge by a new
    path to the same destination. Escape in a windup cancels only the windup. A Stagger or a hold in place only pauses it.
  - **While paused.** A walk -- a press, a hold, "Walk here", a container or creature walked to -- is queued: the
    destination and the path are set at once and the player follows them once the game runs again. A walk into range
    is refused while paused ("Denied while Paused"), since it ends in a use, and a use is refused while paused.
  - **A second, wider search.** A walk's first search covers its start and goal plus `SearchMargin` (16) with a
    budget of `NodeBudget` (4096) nodes. When a walk into range's first search reaches no place the aim is allowed
    from, it searches once more over `WideSearchMargin` (64) with `WideNodeBudget` (32768) before it is refused Out of
    Reach, and searches wide for the rest of the walk; a refusal still costs nothing to repeat. A walk to a tile or an
    entity never tries wide: one it can't reach -- a wall clicked, a room closed off -- is walked as near as the first
    search gets, and a second, futile search on every click or held tile would only cost frames.
  - **Straight lines.** Where several paths cost the same, the search keeps to the straight line from start to goal
    (`IGridPathRules.StraightLineEnd`): equal estimated totals (quantised, so float noise ties) are taken nearest the
    line first, and a node reached again at an equal cost takes the parent nearer the line. So an open-ground walk
    never makes its diagonal steps all at once and then runs straight.
  - **Arriving.** A walk ends the frame the player stands where it stops; a chest or shop then opens once the step's
    slide ends (see "Steps slide and the camera follows"). A walk into range arrives only once the player may act, so its
    confirm is never refused for waiting.
  - **Refusals.** The same target refused from the same tile is answered without searching, so a held button over
    an unreachable tile costs nothing.
- **The map's mouse** (`MapWindow`'s press hooks, which UIEngine offers through `Element.HandlePress` before the
  click):
  - **A left press** walks:
    - Alt is Force Move. A tile the player knows is blocked, by a wall or something that can't move, refuses it
      (`PlayerWalkRefusal.TileBlocked`); a creature or an unseen wall doesn't. A plain walk there still goes as near as it can. Shift stands: a Shift press walks nowhere, and on a creature attacks from where the player stands (Shift-click is "stand and attack", as in Diablo and
      Path of Exile).
    - A container opens in reach, or is walked to and opened.
    - What can be attacked is attacked with the default attack, repeatedly (see "Default attack"). Anything else, or any
      entity while the slot is empty, is walked up to.
    - Ctrl leaves the press to the click, which selects.
  - **Holding the button.** What was pressed decides the hold: a press on an entity keeps its target, and a press on
    the ground follows the cursor. The hold follows only once the cursor has moved `TapThresholdPixels` on screen,
    since the camera moves the map under a still cursor. A held Force Move passing over a tile known to be blocked keeps
    the destination it had.
  - **Armed.** An armed action confirmed out of range, by a click or a single re-press of its slot, walks into range, then
    confirms (`TryConfirmActivationAtTile`, which raises `WalkToUseRequested` for the map window to start the walk); in Ground
    mode a wall walks to the floor beside it. With
    Alt the walk into range is a Force Move. With Shift, or on a double-tap, it never walks: what is armed is used from where the player
    stands, on the clicked tile when it is in reach; else, in Target mode, on a target in reach near it (as a click would
    mark one, `NearestTargetTile`); else on the nearest tile it can be aimed at toward it -- a spell
    cast at its maximum range toward the target, a swing at the air (`TryConfirmActivationInPlace`, `standsInPlace` on
    `TrySelectActivationTarget`); the hover preview shows the same while Shift is held (`PointerState.HeldModifiers`,
    published by `UiInputController`). The walk carries what was armed (`ArmedActivation`, on `ArmedWalk`)
    and disarms it, so arming something else on the way only shows its reach and shape: the walk goes on, and on
    arrival uses what it set out to use (`ActionTargetingController.TryActivateAtTile`), leaving the new arm armed.
    Confirming the new arm replaces the walk, by a walk of its own or by being used. Escape and a right-click tap
    disarm first, and stop the walk only when nothing was armed or pending. When the use can't happen on arrival --
    blocked, not ready, nothing to land on, the item gone -- the cursor says why (`TryActivateAtTile` returns it) and
    nothing is armed again, since that could replace something armed on the way. A walk with something to do on
    arrival (a use, Open, Loot, Trade) that ends short, blocked or with its target gone says so too; one the player replaced
    or stopped says nothing.
  - **Refusals.** A refused walk is not searched again until the target, the player's tile, the walls
    (`World.SightVersion`), the fixtures in the area it searched or what the player has explored changes. A fixture
    is a Blocking entity that can't move and isn't a creature skeleton (`PathFixtureChanges.IsFixture`, which the path
    rules read too: a skeleton is a creature not yet built). `PathFixtureChanges` (a context member MovementModule
    tracks) keeps a count per neighborhood, bumped for every neighborhood a fixture's footprint covers when World
    places one, one stops blocking (`World.BlockingEntityPlaced`, `World.BlockingEntityLeft`) or a skeleton is built
    into one (`CreatureSkeletons.Built`); a walker -- the player now, NPCs later -- sums the few neighborhoods its
    search area covers (`VersionIn`), with no subscription of its own, so creatures coming, going, walking or
    streaming in as skeletons, and fixtures out of its reach, never clear a refusal. A press on a container the player may not loot
    (`ContainerAccessRefusal.LootReserved`) says "Loot reserved" at the cursor, at once or on arrival beside it.
  - **The word at the cursor** says what a left click would do when that is more than walking:
    - One function decides, `MapWindow.DecideClick`. The press and the click carry out its `MapClickAction`, and
      `MapClickCursorText` shows its word, so the two can't disagree.
    - First match wins: something armed, nothing; Ctrl, "Inspect"; Shift, nothing but an attack; Alt off an item label, "Force Move";
      a shop, "Trade"; a chest, pile or destroyed shop, "Open"; a corpse, "Loot"; either with "(reserved)" while a destroyed container's or a corpse's loot is someone else's; something a click attacks, with or without Shift, the
      default attack's name (`PlayerCommands.DefaultAttackName`), except while paused, when an attack is refused. Any other creature or
      plain ground says nothing.
    - It hides off the map, while dragging, while a button is down (a held walk ignores what the cursor passes over), and
      while a menu or popup is open, since the next press only closes that. It shows while paused.
    - Over a tile that refuses a Force Move it says "Can't move there" with the refusal cursor
      (`MapClickRefusalInputHandler`), from the rule the click is refused by.
    - The menu option and the label over a walk's destination use the same words (`OpenOptionLabel`). The menu adds "*"
      to the option a plain click takes, so only one occupant's is marked. With no default attack
      bound, Attack has no mark.
  - **The menu.** "Walk here", Open, Loot, Trade and Attack take the same paths as a press. "Walk here" isn't offered on
    a tile the player knows can't be walked on (`IPlayerWalkView.IsKnownBlockedAt`, the rule a Force Move is refused by),
    asked on the player's layer whatever layer is shown.
    It gets the "*" where a plain click walks to the ground.
  - **Dodge.** It goes on its key toward the held WASD keys or the cursor (see "A dodge goes on its key, never
    armed").
  - **The camera** always follows the player outside Admin Mode (see "Steps slide and the camera follows"). Right-drag panning and Home exist only in Admin
    Mode, and switching it off homes the camera on the player.
- **Drawn** (Phase 8, 2026-12-18). The path still ahead is a red line on the ground, not a tile wash, so it never
  competes with the targeting, telegraph and container washes on the same tiles:
  - The line runs from the centre of the player's footprint through the centre of the footprint at each step.
  - An outline marks the footprint the walk ends on.
  - Both are ground marks (`MapGroundMark.Line`/`Outline`), drawn by `MapRenderer` (`MapGroundLines`: thin rotated
    rectangles at `TileToScreen` positions, so they follow any projection) after the ground and before what stands
    on it.
  - A segment with an end on an unexplored tile, and the outline around an unexplored end, are drawn at half strength:
    the path there is a guess, planned as if the dark were open (Decision 9), so the line never breaks off and jumps.
  - A refused tile and an unreachable destination keep their red wash.
  - The arrival purpose is labelled over its target.
- **Measured** (Release, seed 1, frames 600-3600, ms/frame):
  - **Search cost.** The median search is 0.06 ms for a 1x1 and 0.09 ms for a 3x3 (p95 0.21 / 0.36 ms). In play a
    search costs about 1 ms, since destinations sit behind walls, and there is at most one a step.
  - **Nobody walking.** Against the `pre-pathing` baseline, 5 runs each, both builds simulated the same world:
    `EcsContext.Update` 1.233 against 1.255 (ab-20261218-162957).
  - **Walking.** With `--benchmark-player-walk`, `EcsContext.Update` is 1.237 headless (1.247 at Phase 3). Windowed it
    is 1.728, with `Shell.Draw` 0.320 and `Draw.Base.MapWindow` 0.234 against Phase 0's standing 1.817 / 0.357 /
    0.279. Walking itself costs about 0.01 ms a frame, outside every row.
  - **The walking tour on seed 1 now walks less.** Since a Stagger stopped ending a walk, the player stands staggered
    by a creature near the start instead of moving on: 2 walks and 6 searches, against Phase 3's 8 and 22. The
    figures still compare, but they cover fewer searches.

### Default attack (2026-12-23)

`PLAN-default-attack.md` holds the full rules. One left click on a creature attacks it until it dies or the player does
something else. Decisions, so they aren't re-asked:

- **The slot** is `HotkeySlot.DefaultAttack`, above F in the hotbar's Utility column. It has no key
  (`HotkeySlotLayoutEntry.Key` is null) and shows the cursor arrow `⬉` where the key goes. F is `Utility1` and still holds
  Dodge. The bar is always two rows tall; a single row of number slots is centred.
- **What it holds is Game's rule** (`DefaultAttacks.CanBe`, enforced by `HotkeyBindingCommands`): an action that can be aimed
  at someone else. Items, menu commands, toggles, dodges and self-only actions are refused, with the refusal cursor and no
  glow, and the slot dragged from keeps its binding.
- **A race names the player's** (`RaceFacet.DefaultAttack`, optional; a hybrid's is its first race's). `PlayerKit` grants and
  binds it: an ordinary binding, so "still the race's" is a comparison with the race's action and nothing more is stored.
  Creatures don't get it: they pick among all their melee actions and aim at their own tile, which a one-tile attack
  would hit.
- **New single-target actions, not Quick Attack**, which would also hit the shopkeeper beside the goblin clicked: Punch
  (Human), Claw (Goblin), Chilling Touch (Ghost) and Spark (Fairy, a projectile). The melee three have a minimum range of 1,
  so none can hit its user.
- **What can be attacked is one rule**, `AttackTargets.CanBeAttacked`: anything else on the player's layer that is alive, has
  health and has no loot or shop window. Shrines count for now. "Hostile only" will change this rule alone.
- **It aims at the creature, never a tile** (`PlayerAttackRules`): at its nearest footprint tile in range, whichever was
  clicked, and in Target mode wherever the action allows it, whatever mode the player is in.
- **`PlayerCommands.Attack` holds the attack**, not Presentation, because it already sees everything that ends one. It isn't in
  the use slot, so a wait of any length never expires it, and a use the player asks for goes ahead of it. The target is an
  `EntityKey`, so a creature reusing a dead one's id is never attacked.
  - **Goes on through** a dodge, a Stagger, a hold in place, arming something, opening a window and the target moving away,
    which it follows. The walk it makes is its own, not the player moving.
  - **Ends when** the target dies, goes or is out of sight; the player uses anything else, moves or walks; the slot holds
    something else; Escape or a right tap reaches it; its own windup is cancelled; or the player dies or is teleported.
  - **Ends with the reason at the cursor** (`AttackRefused`) when a cost can't be paid, the action is blocked, or there is no
    way to the target. The blocker is asked only when a use is due, so mana regained while the lock ran counts.
  - **Clicking the same target again changes nothing**, so rapid clicks neither speed it up nor interrupt it.
- **Shift never walks.** In range it repeats, and ends when the target leaves range. Out of range it is used once, as far as
  its reach goes toward the target.
- **A click and the menu's "Attack"** are one path, `MapWindow.TryAttack`. The option is greyed out while the action is
  blocked.
- **Tests:** `DefaultAttackTests` (the slot, the races, the binding rule) and `PlayerAttackTests` (what starts, repeats and
  ends an attack). It was not benchmarked: nothing here runs per creature.

### Sprite fit outside the map (2026-11-20)

**A sprite drawn outside the map keeps its width-to-height ratio.** It is scaled as large as fits its container,
then placed on the container's bottom edge, centred across, so a tall creature or shrine shows whole in a square icon
and a wide sprite stands on its feet. A quarter-turned cell fits by its turned shape. A glyph is unchanged: it is
already centred on its ink.

How it's built:
- `SpriteFit` (`Fill`, `Contain`) is a required parameter of `SpriteRenderer.Draw` and `SpriteOrGlyphRenderer.Draw`,
  so every call site states its mode and none keeps a stretch by default. The rectangle comes from
  `SpriteFitMath.Contain` and is snapped through `PixelRectangle`.
- `Fill` is the map's placed sprites and the Workshop's placement and link previews (`SpriteCellDrawer`): placement
  (`SpritePlacementTiles`) has already sized their rectangle, and what they show is the map.
- **An icon the size of text** goes through `SpriteOrGlyphRenderer.DrawSmall` instead, which shrinks it to exactly its pixels
  ("Icons in text").
- Everything else is `Contain`: every icon (through `IconElement` for buttons, details, rows and chips), item cells,
  currency, the drag ghost, folders, the hotbar's radial fill, and the map's loot-bag and charging
  badges, which are icons over the map rather than placed sprites.
- Every icon reaches the drawing through `SpriteOrGlyphRenderer`, so a new sprite drawn anywhere goes through it too,
  never a texture draw of its own.

### Shadows under flying entities (2026-11-24)

**Something on the Flying layer casts a shadow on Ground, and that shadow is how the player knows it is overhead.** It
replaced the blue "^" layer badge for that case (`PLAN-flying-shadows.md`).

Why a linked sprite set rather than "Visual 2D lighting":
- The lighting item draws the light map that "Field of view and perception" will provide, and that isn't built. The
  flying cue is information the player needs now.
- What the player needs is per tile, and the map already stores it: the Flying bit of the column occupancy masks, the bit
  the "^" badge read. A Cardinal linked set needs only that bit and its four neighbours'.
- A sprite-shaped shadow needs a silhouette pass, a render target and a projection, and in the three-quarter view it
  says "something is above you" no better than a footprint patch.

The rules:
- **Only on Ground, only from Flying.** A Ground tile is shadowed when anything on the Flying layer covers it, every
  tile of every footprint. Nothing casts a shadow onto Underground. The "^" and "v" layer badges are gone from every
  view (2026-12-23): they gave away what the player had no sense of.
- **Shape:** no art (2026-12-22). `TileShadowShapes` (UIEngine) makes one texture of 16 soft shapes in code, each the
  shape of a tile's ground in the projection, one per Cardinal mask, so neighbouring flyers join into one patch. `MapDrawOrder` reads the
  masks from a bit grid one tile wider than the grid on every side, so a shadow the screen edge cuts stays joined.
- **Draw order:** a `Shadow` item comes after its row's occupants and before the next row's overhangs. It lies over
  corpses, piles, Tiny occupants and whatever stands on the tile, and anything anchored in a lower row draws over it.
  Known limitation: a tall creature standing in a shadowed tile is darkened only across that tile, and its sprite above
  stays lit. Darkening whole standing sprites belongs to the lighting item.
- **Strength:** `MapRenderer.FlyingShadowOpacity` (0.55). The shadow is blended, so it compounds with darkness already
  on the ground. Two Flying occupants of one tile set one bit and cast one shadow.
- **Light cancels it.** `SpriteDrawMode.Shadow` (UIEngine) scales the draw by one minus the glow's strength under the
  pixel and never lights it (`SpriteUber.fx`, drawn with `SpriteGlow.AtPixel`). The glow is the shown layer's, so only
  same-level light cancels a shadow, and strong light washes it out while weak light thins it. Any light later added to
  the glow texture cancels it the same way. If "bright" should become a threshold, it is one constant in the shader.
- **The Inspection window names it.** Basic inspection of a shadowed tile while Ground is shown ends with a "Shadow"
  block, no icon, saying something is in the sky above the tile ("something large" or "something huge" by the biggest
  flyer's `EntitySizeCategories.Of`), never what it is. `FlyingShadows` (Presentation) is the one rule the map's planner
  (`CastingLayerMaskOnto`) and the inspector (`TryGetLargestCasterSize`, `DescriptionFor`) both read.

### Target schematic (2026-11-27)

**Item Details', Action Details' and the Workshop's targeting preview is a schematic, not a tile grid**
(`PLAN-target-schematic.md`). It draws distances at a few fixed lengths and writes the real values on dimension lines,
like a tube map with a dimension drawing's numbers.

- **Pieces.** `StrokeRenderer` (UIEngine) draws everything: lines, dashed and centre lines, arcs, circles, diamonds,
  arrowheads, centre marks, break marks and hatching, as turned strips on any `ISpriteDrawTarget`.
  `TargetSchematicPlanner` (Presentation, `UI/Targeting`, pure) turns a `TargetingSpec`, the details mode and any placed
  auras into a `TargetSchematic`: strokes (each with a role that picks its colour) and label slots.
  `TargetSchematicElement` draws the strokes.
- **Labels are stats.** Each slot is filled with a stat line keyed `targeting:<label>`
  (`ItemComparisonStatExtraction.ExtractTargetingStats`, `TargetingKeyOf`), so it has a tooltip, a comparison colour
  and Advanced mode's change. Range, area size, cone width and a ring's inner radius are compared; Advanced callouts
  aren't. None of them is a text line any more.
- **Bands, not scale.** `TargetSchematicBands` sets the lengths: path 1, 2, 3 or 4 units, a break mark from range 10,
  shape 1 to 2.5 units. `PlanToFit` stretches the path up to 3x where the row has room, easing it in quarters before
  the unit shrinks (16 px down to 7). The cap is 96 px tall, 200 in Advanced mode.
- **Advanced callouts** appear only when a spec departs from the default (`CalloutsOf`):
  - minimum range, as a hatched zone plus a dimension;
  - hit count, as a ⊗ after any break mark;
  - path end ("Set distance");
  - walls ("through walls" or "bounces ×N");
  - "Required LoS";
  - "Blocked by walls", with a dashed outline;
  - "one target", with a faint shape. Its radius reads "Splash N" in both modes.
  Callouts with no place of their own stack in a column right of the drawing. There is no overall-reach dimension:
  range plus radius says it.
- **Auras.** A used activation's `AuraSourceGrant`s (`ActivatableDetailsSections.AurasPlacedBy`) are drawn where it
  lands, as shaded diamonds under its shape, with the first one's "r N" on its own dimension row. Their sections show
  no reach of their own. A toggle's aura, or one granted with no activator, gets a schematic of its own: the station
  inside the diamond (`PlanAuraReachToFit`). Bands step outermost first, in the aura's glow at its strength there, up to
  6 (`AuraBandColor`); `None` falloff is one flat band. An aura that only gives light is drawn as its light: circles shaded by `LightFalloff`,
  out to its size plus `LightExtension`, which is also its "r N" (`TargetSchematicAura.Reach`).

### Held effect icons and tooltips (2026-12-04)

`PLAN-player-status-icons-v2.md`. Everything an entity holds -- a status effect, a stat modifier, an immunity, the
potion cooldown -- is drawn and described from one answer per question, so the Health window, the HUD and the details
views can't disagree.

- **Icons.** `HeldEffectIcons` gives a `HeldEffectIcon` (sprite, glyph, colour name, `HeldEffectIconMark`):
  - each built-in damage type has a sprite (`PresentationSpriteIds.FireDamage`, ...) and a glyph, and a type with none
    takes its nearest ancestor's (Slashing takes Physical's). A mod's type with neither shows only its name, never "?";
  - a status effect takes the sprite of the damage type its ticks deal, so Burning is Fire's and Poison is Toxic's.
    Paralysis has only its glyph. The glyph is Game's `StatusEffectTypeFacts.GlyphOf`, in `EffectKeywords.StatusColorOf`;
  - a modifier's glyph is derived from its target group, coloured by its condition's damage type or its target, and
    marked Buff or Debuff;
  - an immunity shows what it stops (its first damage type, else its first status effect), inside a shield on the HUD
    and alone in text, where it would be too small to read.
  Every glyph is in Symbola-Emoji.ttf, the font family's fallback. A glyph is never bold: the bold face has no fallback.
- **Names and descriptions.** Every status effect and damage type is written with its icon first, wherever it is named:
  lines, titles, tooltips, conditions and sources (`EffectFormatting.AppendStatusEffectName`, `AppendDamageTypeName`; both
  through `AppendIcon`, the one place an icon is written into text). Plain Physical stays unnamed but is marked
  ("4 ⚔ damage"), because its keyword has no colour.
- **Authored text gets its icons by itself** (`AuthoredText`): a word in a summary or description that names a damage type
  or status effect, in that name's own colour, has its icon put before it. Both must match, so `[color=Fire]lava[/color]`
  and a plain "fire" have none, and no record names an icon. The Workshop's previews show them too.
- **Paralysis** holds the action lock, so a Freecast action or item
  still works while paralysed -- deliberately, as a quality-of-life rule, and its description says so. Paralysis holds
  the entity in place (`ActionLockGate.HoldInPlace`, `ActionLockComponent.HeldInPlaceUntilFrame`): until the hold ends
  no lock it is given ends sooner, so Dodge's `CancelsWindup` frees nothing; a dodge takes no step
  (`PlayerCommands.CanStepToward` is false and a used dodge's step is dropped), so an armed Dodge offers only the
  player's footprint, its WASD hints are gone and the keys don't confirm it -- the player dodges where it stands.
  A hold never shortens a lock already running past its end. Being held interrupts the entity as a Stagger does -- one
  event, `EntityInterruptedEvent` with its `InterruptionCause`: ActionsModule cancels its windup, keeping the lock, and
  PlayerCommands drops the player's buffered command. Under a hold, `ActionLockComponent.UnlockedWithoutHoldAtFrame`
  keeps the lock as it would be without it (the one running when the hold began, then any `Lock` or `Release` given
  during it); curing Paralysis (`StatusEffectRemoval`, at its `now`, through the applier's `removed` hook:
  `ParalysisEffects.Cure`) ends the hold and puts that lock back (`ActionLockGate.EndHold`), keeping one running past it.
  A status effect's description is `StatusEffectTypeFacts.DescriptionOf`; a modifier's is `DescribeModifier`, worded by
  whether the magnitude raises or lowers what it changes; an immunity's is `DescribeImmunity`.
- **One tooltip.** `HeldEffectTooltip` builds every held effect's tooltip: its Health window row without the duration as
  the title ("3 ☠ Poison", "+2 🗡 Damage", "🔥 Fire Immunity", "Potion Cooldown"), then the description, the time left,
  an empty line, and the sources as rows. The row and the title come from the same `EffectFormatting` call. Item Details
  grant lines carry the same title and description, with no time or source. Every tooltip has a white exterior glow
  (`WindowPalette.TooltipGlow`); buttons keep their plain tooltips.
- **The HUD** (`PlayerStatusEffectsContent`) is always two rows tall: buffs on top, debuffs below, and the debuffs on
  top while no buff is held. Within a row the order is status effects, modifiers, then immunities or the potion
  cooldown, each in the Health window's `ColumnOrder` (permanent before temporary, then alphabetical -- never by time
  left, so nothing shuffles as it runs down). Modifiers share an icon by target, operation, condition and polarity
  from any source (`HudHeldEffect.IsGroupOf`); several in one icon get `HeldEffectTooltip.ModifierGroup`, a row per source with its own
  amount and time left. Stacks above one and the cooldown's seconds are a corner badge. A row past its width ends in a
  "+N" tile whose tooltip lists the rest. The rows are regrouped only when a signature of what is held changes; badges
  refresh in place. One hit-test covers both rows -- the tooltip path already takes a title and rows, so no element per
  icon. Icons are 24 px, each drawn from its sprite where the manifest has one (`HeldEffectIcon.SpriteId`, through
  `SpriteOrGlyphRenderer.DrawSmall`, as floating text's are), else its glyph; badge text is a `KeyedCache` per icon slot.
- **Status effect damage.** A status effect deals its own damage type (`StatusEffectTypeFacts.DamageTypeOf`: Burning
  Fire, Poison Toxic -- the type was renamed from Poison so the two read apart), read by the tick systems. Resistances
  reduce a tick once, through the same IncomingDamage path as any hit, and never below
  `HealthDamage.MinimumStatusEffectTickDamage` (1, the tick's total); only an immunity stops it. A damage-taken modifier
  that reaches a status effect's type says so: "Takes less fire damage, including status effects (min 1)."

## Pause modality

`UiLayerStack`'s "menu mode" already implements the generalized modal concept TODO.md's old "Pause
modality" item asked for (input-block + dim for any window that opts in, reusable with zero new
GameLoop code) -- built in a past session, just never reflected back into the TODO text.

- `IsMenuModeActive` (`_menuWindows.Count > 0`) is what `GameLoop.Update` reads:
  `!(MapWindow.IsPaused || Layers.IsMenuModeActive)`. `NotificationCenter.HasBlockingNotification` and
  the old `Inventory.IsAnyWindowOpen` still exist but neither is read by `GameLoop` anymore.
- `OpenMenuWindow(window)`/`CloseMenuWindow(window)` -- any window opts in with one call each way.
  4 consumers: `NotificationCenter` (System notifications), `WindowLifecycle<T>.Open` (Inventory,
  Ability Score). A future Equipment/Options menu needs zero new modality code.
- Input blocking, gated by `IsMenuModeActive`: mouse (`TryHitTestInteraction` -- only ContextMenu tier,
  open menu windows, `User`/`Tooltip`, and `MarkMenuModeExempt` elements are reachable), keyboard
  (`RouteHotkeysToFocusedElement` via `IsReachableDuringMenuMode`), Escape (`BroadcastToElements` sweep
  skipped).
- Dim: `MenuModeDimRenderer.Draw` -- one `Color.Black * 0.55f` full-viewport quad, drawn by
  `UiLayerHost.Draw` right before `Layers.BottommostMenuWindow`.
- `MarkMenuModeExempt(element)`: 4 call sites -- hotbar window, Notification folder tile, Inventory
  folder tile, Health window's opening button (persistent HUD entry points that must stay reachable).

**Design decisions (not gaps):**
1. Menu mode is menu-vs-everything-else, not menu-window-vs-menu-window -- multiple menu windows (e.g.
   Inventory + Ability Scores) stay independently clickable. Deliberate; a future window needing true
   exclusivity needs its own mechanism.
2. Escape only dismisses the topmost menu window (`TopmostMenuWindow`, raise-to-front order) -- the one
   place menu-window exclusivity does apply.
3. `MapWindow.IsPaused` (Space) stays separate and non-dimming -- a tactical freeze, not "a panel is
   open"; conflating the two would block using the hotbar/inventory while paused.
4. No `UiLayer` tier that can be hit is needed above `ContextMenu` for menu mode -- every menu window is treated
   equally.

**Test coverage**: `Tests/Presentation/UiLayerStackTests.cs` + additions to `UiInputControllerTests.cs`
are the first dedicated coverage (previously one incidental test touched any of this).

## Windows that stay open through input

Arming or using an action, an item or a drop (`ActionTargetingController`) closes every closable
window so none blocks targeting on the map. A window that watches the game run (Diagnostics, F3) is
most worth seeing at exactly that moment, so it opts out.

- The window declares it: `ElementChromeOptions.StaysOpenWhenInputClearsWindows` ->
  `Window.StaysOpenWhenInputClearsWindows`, reset on every `Build` like the other chrome flags, so a
  pooled window never inherits it. First consumer: `DiagnosticsWindowController`. No call site names a
  window.
- Each sweep states why it runs: `UiLayerStack.CloseAllClosableWindows(ClosableWindowSweep)`.
  `ForInput` (every `ActionTargetingController` sweep) leaves exempt windows open; `Everything`
  (Escape held, `UiInputController`) closes them -- the player asked for everything closed.
- The HUD context menu's "Close All" (`DynamicHudContextMenus`) is its own DynamicHud-only loop and
  closes exempt windows too, for the same reason.
- An exempt window still closes from its close button, its hotkey and a single Escape
  (`CloseTopmostClosableWindow` ignores the flag).

## Global

### Clean up unit tests

`dotnet test` had drifted to 25 failures across 6 independent root causes, all fixed:
- `MapWindowTests.cs` camera math: the game's tile is 36 px (`GameMapView.TileScale`), test file assumed stale 18px.
  Added `TileSizePixels`/`ViewportColumns`/`ViewportRows`/`ScreenCenterColumn`/`ScreenCenterRow`
  constants, verified against the real camera.
- `ContextMenuController.Open` NRE: `ElementPoolService.GraphicsDevice` never wired in tests. Fixed via
  internal `ScreenBoundsOverrideForTests` + `TestElementPoolServiceFactory.CreateContextMenuController`.
- `FreeIdPool`/`EntityManager`: `Release` on an unissued/already-released id is a deliberate no-op, not
  a bug -- tests rewritten to assert the no-op contract.
- `PlayerActivityLog.DescribeEntity`: doc comment and output never agreed (doc said `"id (Name)"`, code
  produced `"Name (#id)"`) -- fixed the doc comment + tests to match the real output.
- `Fairy.PunchDamage` balance edit (5->3) had left a stale test literal.
- `SimpleHealthComponent.ToString()` casing typo in test assertion ("invalid" vs "Invalid").

### Drag-drop resolution extracted into per-feature resolvers

`UiInputController.ResolveContentDrag` had grown a branch per drop-target-aware feature (plain
transfer, shop buy/sell, trade window). Replaced with `Presentation/Input/DragDrop/IDragDropResolver`
+ `DragDropContext`: each feature owns its own resolver (`TradeDragDropResolver`,
`ShopDragDropResolver`, `PlainInventoryDragDropResolver` as the always-claiming fallback), tried in a
fixed priority list (Trade -> Shop -> Plain) built once in `UiInputController`'s constructor --
`ResolveContentDrag` itself is back to gesture recognition + hit-testing + dispatch only. `TryResolve`
returning `true` means "this resolver owns the drag based on who the endpoints are," not "the
underlying action succeeded" -- an ineligible shop/trade drop is claimed-and-refused, never falls
through to a plain transfer. A future drop-target feature (Magic Menu, Equipment slots) adds its own
resolver to the list without `UiInputController` learning anything new. `UiInputControllerTests.cs`
needed no changes -- its 35 `Drag_*` tests drive the real `Update` input pipeline black-box.

### Global U/I/O window-toggle hotkeys landed

A `KeyPressInputHandler` per key, registered in `ShellBootstrapper` (was `UiInputController.HandleWindowToggleHotkeys`) -- U/I/O toggle Health/Inventory/Ability Score,
unconditional/edge-triggered like Tab/Escape/F12, gated on `!IsTextBoxFocused` since (unlike those)
they're printable characters. Each controller (`HealthWindowController`/`InventoryWindowController`/
`AbilityScoreWindowController`) got a new public `Toggle*Window()` wrapping its existing private
`WindowLifecycle.Toggle()`. The three HUD-trigger buttons were resized to match `HotbarContent.SlotSize`
(`HealthWindowChrome`/`InventoryChrome`/`AbilityScoreChrome.ButtonSize`, all now one shared constant
instead of three independent `HudChrome.EntrySize.Y` copies) and each grew a hotbar-style corner
`HotkeyLabel` overlay (`ButtonOptions.HotkeyLabel`, drawn via the same `ContrastTextRenderer` hotbar
slots already use, sized off a new `FontChrome.ButtonHotkeyLabelFontFraction`).

### UI consistency: one path for every input (2026-11-10)

**Rule: whenever several inputs can do an action, they share one path and one result.** A gesture (click, double-click,
drag, hotkey) calls exactly what its menu option calls, and the option's Enabled is that path's own "can I" answer --
never a copy. A menu option that can't be taken now is shown disabled, not left out.

- **Double-click is the engine's** (`UiInputController.DispatchClick`): a click records the element that handled it; a
  second click within the OS double-click time, on that element or a descendant, is first offered as a double-click
  (`Element.HandleDoubleClick` -> `OnContentDoubleClickAction(Point)`, the `DoubleClicked` event its default) from the
  element under the cursor up to the first click's handler, and is a plain click when nothing takes it. The first click
  is never held back, so a double-clickable element's single click must be harmless as half of one. A double-click ends
  the pair, and a click with Ctrl or Shift held is never part of one: it changes a selection. `ListView` rows and the map use the position; the old opt-in (`WantsDoubleClickDetection`, `RaiseClicked`)
  and ListView's own timer are gone.
- **What a double-click does:** the map opens the topmost container on the tile the first click selected (never after a
  click that confirmed an armed activation); a notification category badge opens them all (its menu's Open All); a stack
  moves whole while a loot window is open (Take / Give) or buys or sells whole while a shop is open, in
  place of arming; a trade column's stack leaves the trade; otherwise the player's stack arms (or opens loot boxes).
- **Reaching a container is Game's** (`Game.Modules.Containers.ContainerAccess`): which window an entity's items open in
  (`ContainerWindowKind`: a dead entity's loot, a standing shop's shop, a container's loot) and why the player can't
  reach them (`ContainerAccessRefusal`: footprints not touching, loot reserved). `ItemDrops` asks it for dropping into a
  container and `MapViewQuery.GetInteraction` hands it to Presentation (`EntityInteractionView`: also `IsContainer` and
  `HoldsAnything`). `MapWindow.TryOpenContainer` and `TryTakeAll` are the map's one path for each option and gesture.
  Admin Mode's override of loot reservations stays Presentation's (`MapWindow.AllowsAccess`).
- **Take All is one command** (`LootCommands.TakeAll`: mark looted, every stack, all currency): the loot window's button
  and the map's menu option on a chest or pile (not a corpse), disabled when it holds nothing or is out of reach. The loot window's
  currency Take is disabled when there's nothing to take.
- **Every shop trade is a deal** (`Game.Modules.Shops.ShopDeals`): each side's stacks and Gold from a holder (the player
  or shop, or a trade offer entity), valued at the shop's stock-aware bulk prices (same-item stacks together, the shop's
  staged stacks counted as its stock), refused by one rule (`ShopDealRefusal`: not a shop, stack missing, not accepted,
  sell cap, no room, Gold missing, offer too low) and completed all or nothing. A direct buy or sale is a deal of one stack or
  several (`ShopDeals.Purchase`/`Sale`); the trade window's values, Complete and
  Balance Offer read the deal (`TradeWindow.BuildDeal`). Every completed deal, a direct buy or sale
  included, is announced once with both sides' values, the player's Gold and whether the shop's side was empty
  (`ShopDealCompletedEvent`, by `ShopCommands.TryCompleteDeal`); Gold given outright to a shop -- the currency row's Give,
  a currency drag (`ShopCommands.TryGiveCurrencyToShop`) -- is announced the same way, as a deal whose shop side is
  empty. "Scammed" unlocks on the first deal where the shop gave something but less than the player's side was worth,
  "Angel Investor" on the first that gave the shop Gold for nothing (Gold given outright among them) -- never both from
  one deal. Buy and Sell offer the amounts the deal rule takes
  (`ShopCommands.GetPurchaseLimit`/`GetSaleLimit`).
- **Gold staged in a trade is still its owner's.** A direct buy or sale counts it, and pays from the payer's own Gold first and their
  trade column for the rest (`ShopDealSide.StagedGoldEntityId`). The shell binds the two columns once
  (`ShopCommands.WithTradeOffers`), and everything in Presentation uses that `ShopCommands`; the session's own knows no columns.
- **What a shop cell shows is the deal rule's answer** (`InventoryItemStackCell.DealableQuantity`; plan `PLAN-shop-cell-greying.md`):
  - All of the stack: as usual. None: the cell is grey. Part: a card reads "10/50" and "50/250G", the wholes in grey, and an icon's
    count is grey, since "123/999" can't be read at 36 pixels. Both prices are the rule's, because each unit has its own.
  - It only informs. A plain drag or double-click still means the whole stack, and asks the rule itself (`StackMoves`).
  - A trade column's cell is grey only when the item itself stops the trade (the shop is at its cap, say), never for Gold: goods may be
    paying. The shop's column never is, and staging still asks only whether the shop trades in the item (`CanStageInTrade`).
  - It is worked out for the whole grid when `ShopDealInputs` changes (the open shop and its prices for this player, the inventories'
    versions, each side's Gold), prices and stock colours included, which used to go stale while the shop's stock was staged.
    New cells always ask. A new thing a deal depends on belongs in `ShopDealInputs`, which the drag's refusal reads too.
  - Cost: about 1 ms in Release for 200 stacks that can each be dealt only in part. Two things made it 8 ms: a refusal valued its stacks
    twice (now `ShopDeals.PurchaseRefusal`/`SaleRefusal`, once), and `ShopStockPricing.GetTotalStock` read each stack's
    `ItemDefinitionId`, which takes a lock. **A loop over stacks compares `ItemId`.**
- **Arming goes through the action lock** everywhere, as a hotbar press always did: only the confirm waits on it. The
  inventory grid no longer reads the lock.
- **One set of words** (`ActivationMenuLabels`): "Arm"; on the armed hotbar slot, what its press does -- "Drink" (a
  potion), "Cast" (a spell or scroll), "Activate" (a wand, anything else); "Turn on"/"Turn off" for a toggle.
- **Toggles in Ground mode are armed before turning on** (`ToggleArming`), actions and items alike, since that puts
  something on a tile; Target mode and turning off happen at once. A toggle *item* turned on in Ground mode is aimed as a
  Drop of one unit (`ActionTargetingController.TryGetArmedToggleDrop`: the drop's targeting and refusal, cursor text,
  container wash and ghost through `AimedDrop`), and Game lights the unit and drops it on the aimed tile through the drop
  rule (`ToggleItemGroundPlacement`, Inventory's seam, filled by ItemPiles' `ItemDropGroundPlacer` over `ItemDrops`).
  Whoever holds a lit unit holds its effects, so the pile radiates its aura and owes its upkeep -- a toggle with upkeep
  goes out the first time a pile can't pay. A refused drop leaves it lit and carried. Design B of the two considered:
  anchoring the aura while the item stayed carried was rejected, since it leaves the item in the pack while it works
  elsewhere and needs a placement state every transfer must carry.
- **Turning a toggle off behind an open menu happens at once** (2026-12-24). "Turn off" in the inventory seemed not to
  refresh the cell. The cell was right: the use was queued, an open menu window holds the simulation, and so the item stayed
  lit until the window closed (or for good, when the action lock had more than the buffer's 0.25 s left). Drops had the same
  problem. While `UiLayerStack.IsMenuModeActive`, `ActionTargetingController` calls `PlayerCommands.TryTurnOffAtOnce`, for
  items and actions, from a grid or a hotbar slot. It goes through the activation systems' own uses
  (`Toggles.TryTurnOffAtOnce`, `IToggleTurnOff`, `Activations.TryTurnOffAtOnce`), so it starts the cooldown, publishes
  `ActivationUsedEvent` and moves the pressed slot as ever, but neither waits for the action lock nor sets it. A cooldown
  still running refuses it, and doesn't run down while the menu is open. With no menu open a turn-off is queued and timed as
  before; turning on closes the windows and is queued.

### Stack controls: all, half, one or an exact amount (2026-12-24)

Plan: `PLAN-stack-controls.md`. Replaced TODO.md "Stack Controls and Partial Stacks" and "Context menu amount picker".

- **One scheme everywhere**, for items, Gold and Credits: every grid, trade column, currency row, item hotbar slot's menu and drop on the map.
  A drag off a hotbar slot only unbinds it, whichever keys are held.
  - A plain drag or a double-click moves all of it, Ctrl+drag half (rounded down), and Shift+drag asks where the drag ends.
    The keys are read at the press (`IContentDragSource.TryBeginContentDrag`), so letting go of one mid-drag changes nothing.
  - In a menu the verb opens All, Half, One and Choose. A single unit has no submenu: its verb moves it.
  - The currency row has no "Drop All", "Give All" or "Take All" for both currencies at once. The loot window's button and the
    map's "Take All" still take everything.
- **`TransferAmount`** (Whole, Half, or Exactly n) is resolved against what is held as the move is made, so asking for more than is
  left takes what there is, and one amount given for several stacks is taken from each on its own. It holds an int: a stack is at most 65,535 units, but a Gold balance isn't.
  - `InventoryActions.MoveUnits` is the one move between inventories, joining equal stacks where it lands, and
    `MoveTradeOfferUnits` the one for a trade column, whose hotkeys follow: a stack used up by joining another, and a part the
    player takes back, so a slot never stays on what goes to the shop. They replaced `TryTransferStack`, `TryLootStack` and
    `TryGiveOneUnit`.
  - `CurrencyActions.MoveCurrency` is the same for a currency. `TryTransfer` with an int stays all or nothing, for shop deals.
  - `ItemDrop` and `ShopDealStack` carry an amount.
- **A menu row and its drag are one `StackMove`** (Presentation), of one stack or several: what each holds, the most that can move,
  the price if any, and the action. `StackMoves` makes them for items and `CurrencyMoves` for currency. The menu shows it (`ToOption`), and a drag
  carries it out (`DragPayload.Carry`), so they limit, price and ask alike.
- **The prompt** is UIEngine's `NumberEntryPopup`, opened through `IAmountPrompt`: a menu window, so the game holds still. It knows
  nothing of items, and has closed by the time it hands the number over, so a drop that must walk can start.
- **Shift normally means "stand still"** for a drop on the map. A drag picked up with it spends it (`ActionTargetingController.SpendShift`),
  so that drop still walks there.
- **Split and combine** are for the player's own inventory only, since a move into any other joins equal stacks anyway.
  - `InventoryActions.SplitStack`, `CombineStacks` and `CombineEveryEqualStack` (the menu's Combine). Equal means the same item,
    `Override` and cooldown. The stack split and the stack dropped on keep their identity, and a used-up stack's hotkeys follow.
  - What releasing a drag there does is one answer, `StackRearrangements`, read by the cursor text, the refusal and the drop.
  - A stack in use (`InventoryQueries.IsStackInUse`, which drops ask too) gives up no units, but others may join it.
- **A trade deals in Gold alone.** Credits staged in it go back to their owners however it ends. Only Gold did before, which left
  staged Credits in the trade column's entity.

### Selecting several rows of an editable list (2026-12-26)

Replaced TODO.md "ListEditor: select several rows" (`PLAN-multi-select.md`, Decision 11). It covers `ListEditor` and the Workshop
inspector's lists of objects (effect entries), which `ContentInspector` draws itself.

- **A row is selected by a handle at its start** (`RowSelectionHandle`). A click on its content still goes to its fields, and one on an
  inspector heading still opens or closes it.
- **Every selected row shows by its handle, filled with the accent, and an inspector heading turns violet as well**
  (`WindowPalette.SelectedRowHandleColor`, `SelectedRowHeadingColor`). `HighlightColor` can't mark a heading: in the Workshop it is almost
  the navy headings are filled with. The row keys move from has a light outline on its handle (`WorkshopPaletteTests`).
- **One model for both** (`EditableRowSelection`, UIEngine `UI/Selection`): `ListSelection`'s gestures and keys over row indexes, with two
  changes. Delete removes the selected rows, and Ctrl+Up/Down move them instead of moving only the focus. Both are taken even with
  nothing selected, so a second Delete never reaches the record browser and deletes the record.
- **A selected row's buttons act on every selected row, any other row's on itself alone.** The tooltip counts the rows when there are
  several (`EditableRowButtons`).
- **Rows move as a block** (`ListRowMoves`): they keep their order and gaps, and when one has no room none moves.
- **One gesture is one change**: one `RemoveRequested`/`MoveRequested` from a `ListEditor`, one `ContentInspectorEdit`, so one undo step.
- **The selection follows only an edit made through it.** Rows are indexes, so a list changed any other way (undo, a revert, a `SetRows`
  nobody asked for) selects nothing: other rows may stand at the same places. In the inspector, one list has a selection at a time, and
  an element "Changes only" hides is never selected.
- **Focus.** A `ListEditor` is a tab stop and holds the focus itself. The inspector isn't a control, so its handles take the focus, and a
  rebuild hands it to the focused element's new handle, or to the inspector window when there is none.
- **Not covered:** lists of plain values (they have no move or remove buttons either) and a sprite's cells, which are picked from drawn
  tiles (`SpriteCellPicker`). Copying and pasting entries is left to TODO.md "Workshop bulk editing".
- Tests: `ListEditorSelectionTests`, and the selection cases in `ContentInspectorTests`.

### Selecting several stacks in the item grids (2026-12-25)

Plan: `PLAN-grid-multi-select.md`. Replaced TODO.md "Inventory, loot and shop grids: select several cells".

- **One selection in the game, in one inventory** (`ItemSelection`, on `MapViewState`: an entity and a UIEngine `ListSelection<uint>` of
  stack ids). A gesture in another inventory's grid starts a new one there, so an action never means stacks of two inventories. The
  Inventory window's tabs share it.
  - It ends when the window showing it closes. A stack that leaves the inventory leaves it, and one only partly moved, or left behind for
    want of room, stays selected.
  - A stack a tab or the search hides stays selected and is acted on. The count is shown ("4 selected, 1 hidden"), in the menu row too.
- **Gestures**, in reading order: click, Ctrl+click, Shift+click, Ctrl+Shift+click, and Ctrl+A (`SelectAllItemsInputHandler`) on the grid
  under the pointer, else the one showing the selection. A click with Ctrl or Shift held is never half of a double-click, for any
  control (`UiInputController.DispatchClick`).
- **Only a stack that could be dragged away can be selected with others** (`InventoryGridContent.ReasonNotToJoinOthers`), so never a loot
  box, nor, while a shop is open, what it doesn't trade in. Ctrl+click on one says why at the cursor, and ranges and Ctrl+A pass over it.
  Otherwise one loot box would make every action on Ctrl+A refuse.
- **An amount applies to each stack on its own**: Choose asks once, and 3 from stacks of 5 and 2 takes 3 and 2.
- **What each action does is Game's:**
  - Giving, taking and staging move what fits, in order (`InventoryActions.MoveStacks`, `MoveTradeOfferStacks`), refused only when nothing
    fits.
  - Buying and selling are one `ShopDeal`, all or nothing, priced together: ten potions in two stacks cost what ten in one do, so the
    total can differ from the prices on the cells.
  - A drop is one `ItemDrop` of kind `Stacks`: one pile, and from the air one hit and one action lock. One stack in use refuses them all,
    while one gone by the time a walk arrives is passed over.
- **One path for one stack and several.** `StackMoves` and the drag resolvers take a list, and one stack is a list of one. "Arm",
  "Compare", "Split" and "Combine" act on one stack, and are shown disabled with several selected.
- **A drag from a selected cell carries the whole selection.** From any other cell it selects only that one as it starts
  (`ItemSelection.BeginDrag`), so what glows is what is carried.
  - `DragPayload.SeveralStacks` leaves `ItemStackInstanceId` empty, so code that reads one stack can't mistake a set for it.
  - The ghost is the pressed cell's icon with "x4" in the top corner, and the units carried when that is only part of them.
  - A hotbar slot holds one stack and refuses several. Dropped back on the player's own grid, several do nothing.
- **The refusal cursor asks the move the release would make** (`InventoryTransferDropHandler.AreStacksRefused`, `DragPayload.CanCarry`), so
  a shop that can't afford the stacks, or one stack, now shows it. Valuing a deal is too slow for every frame with a large selection, so
  the answer is kept until something in `RefusalInputs` changes: the drag, its target, their inventories' versions or the open
  shop's `ShopDealInputs`. A new thing a move's refusal depends on that can change during a drag belongs there.
- **Escape or a right press cancels the drag itself** (`UiInputController.TryCancelContentDrag`), for every content drag, and does nothing
  else. It used to clear only the map's armed drop, and the release then dropped the item anyway.

### AuraExposureComponent growth: not a leak (leak detector fix)

Investigated 2026-09-26. The leak detector reported `AuraExposureComponent` growing
0 -> ~20k with a flat entity count.

- **Not a leak.** A 36,000-frame headless run (seed 12345) sampled the pool every 600 frames: it
  peaks at ~22.2k on frame 600 and settles around ~17k, one exposure per entity (one effect type in
  use), zero simulated exposures with an overdue deadline (the symptom a missed removal or
  reschedule would leave), and dead owners only transiently (dropped on their next tick).
  `EntityManager.DestroyEntity` clears Multi pools through `RemoveAllComponents`.
- Exposures held by frozen Borough entities rise slowly (45 -> 528 over the run): exposed creatures
  wandering out of the centre neighborhood freeze with their exposure. Bounded, and
  `SkipOwedExposureTicks` handles the resume. It does show creatures drifting one way into Borough.
- **The detector's false positive:** `GameLoop.Update` ticks diagnostics before the first simulated
  frame, so the first sample has every gameplay pool empty or nearly so, and oldest-to-newest
  growth flags each one as it fills (a session under a minute flagged a dozen, including this one
  and `BurningTimerComponent`). `LeakDetector` now also requires growth in the second half of the
  window (middle sample to newest, `RecentPoolGrowthThreshold`, and any growth for the heap
  finding). With it, a 150 s session flags only `MovementDisabledComponent` (385 -> 592).
- **`MovementDisabledComponent` is not a leak either: it's corpses.** Probed over 36,000 headless
  frames (seed 12345), it grew 24 -> 1,114 alongside `DeadComponent` (3,116 -> 22,736), and every
  sample had 0-3 living holders -- the rest were dead. `MeleeDisabledComponent` is the same
  (48 -> 1,333, 0-2 living). A creature killed with every leg disabled keeps the marker: corpses
  don't regenerate, `BodyPartEffectsSystem` still visits them (its driving pool,
  `BodyPartStateComponent`, outlives death), and corpses are only destroyed when their neighborhood
  unloads. So the count is bounded by the corpse population and grows at the death rate, slowing as
  it does -- the event-marker false-positive shape `LeakDetector`'s remarks already describe. The
  markers on a corpse are inert (`MovementSystem`/`ActionActivationSystem` already refuse a dead
  entity).

### Module dependencies: Requires / RunsAfter / RunsBefore, and no optional built-in pools

Landed 2026-09-27. `IModule.Dependencies` (a list of `Type`s that meant both "requires" and "runs
after") became three Id-keyed lists; see CLAUDE.md's Modding section for the rules.

- **Why by Id.** `ModuleSet.Combine` replaces a built-in by `Id`, so a `typeof` dependency on a
  replaced module stopped resolving. That is why modules had avoided real dependencies and read
  each other's pools through `IsRegistered`/`GetOptional*Pool` instead (about 110 places).
- **Why requiring doesn't imply order.** Every component is registered before any system, so pool
  availability never depends on order. Keeping them separate removed the Movement <->
  StatusEffectAura "cycle", which was only an ordering constraint dressed up as a requirement.
- **Bugs found on the way.** Six pairs of built-in modules shared an `Id` (a mod replacing
  Inventory would have replaced Achievements). The mod dry run tried a replacement *alongside* the
  module it replaced, so a real replacement always failed with "already registered".
- **The audit's outcome: every check was hard.** Mods can only add modules or replace them, and a
  replacement must register every component the built-in did (checked in the dry run), so in a game
  every built-in pool always exists. The only ways one was ever missing were tests with hand-picked
  module sets or bare `ComponentManager`s, and per "tests don't drive design" those tests now build
  the full set (`BuiltInTestComponents`, `BuiltInTestModules`) instead. The lazily resolved and
  late-wired pools left over at the time went with the register-first bootstrap (below); the one
  that remains is null for a real reason: no component manager at all (`UiInputController`'s shop
  pool in UI tests).
- **Health never reads a status effect.** Health's regen used to skip a part holding a
  `BodyPartBurningTimerComponent`, a pool Burning registers. That check was already redundant apart
  from the ~1 s before a burn's first tick, since every tick resets the part's regen lockout for
  10 s. Burning now resets the lockout at ignition too, and Health's check is gone.
- **A queued activation clears the step.** Every turn is queued through `IntentWriter`
  (`Game.Modules.Actions`, 2026-11-12): queuing an action or item activation also withdraws the
  other kind's pending request and clears the entity's `NextMapPosition`; a step
  withdraws both pending activations (a FreeCast use that moves nobody does neither, since 2026-12-23); the step an activation causes (Dodge's) is written once it is
  used (`StepFromActivation`), touching no pending request. `PlayerCommands` and the NPC systems
  write nothing else, so `MovementSystem` never reads either activation pool and the rule holds by
  structure. NpcBehavior still runs before Movement, or the step would be taken before it is cleared.
- **Latent bugs the stricter signatures exposed.** `BurningSystem`/`PoisonSystem` passed no dead
  pool to `HealthDamage`, so a dead complex entity that kept burning republished `EntityDiedEvent`
  on each tick that hit a zeroed vital part. Actions resolved through `ActivationEffectResolver` had no
  mana pool, so a mana-restoring ability would have done nothing (only the Mana Potion restores
  mana today, through `ItemActivationSystem`).
- **Checking behavior stayed the same.** `--headless --seed=1 --benchmark-frames=60-120` prints a
  world fingerprint; a `git archive HEAD` copy in the scratchpad gives the baseline. The fingerprint
  hashes pool type *full names*, so moving a component to another namespace changes it without any
  behavior change -- compare with short names when that happens.
- **Performance: neutral.** Headless Debug A/B against `e85de88` (seed 1, frames 600-3600, map
  3072, 5 runs a side interleaved): `EcsContext.Update` 3.98 -> 3.93 ms/frame (-1.3%, within the
  baseline's own spread), no system outside its run-to-run range, worst frames overlapping.
  Same world over the whole range (short-name fingerprint `4185967D5DB33537` on both).

### Register-first bootstrap, self-contained build passes, settings

Landed 2026-09-28. Every object that read pools used to be created empty with `GameModuleContext`
(before any pool existed) and wired later, each its own way (`Wire`, setters, `??=`, a resolved
flag); tests had to repeat the wiring by hand, and missing a step only failed at runtime. See
CLAUDE.md's ECS and Modding sections for the resulting rules.

- **Register first.** The sequence is DeclareSettings → RegisterComponents → Configure →
  RegisterBehavior. Chosen over a post-registration bind hook and over handles (Forge's
  `RegistryObject` shape) because it removes the gap instead of bridging it -- the shape of Forge's
  registry events, Factorio's data stage and Bevy's `build()`. No built-in `RegisterComponents`
  depended on `Configure`, so nothing had to move for it.
- **Staged Engine builder, named for states.** `EcsBuilder.Begin` → `SortedModules` →
  `RegisteredComponents` → `ConfiguredModules` → `RegisteredBehavior`: each type is what is already
  true, its methods the transitions; each stage advances once. Chosen over one `Build` call with a
  callback in the middle.
- **Engine owns every phase, generic over the context.** `IModule<TContext>`; `RegisterBehavior`
  gets the context in `BehaviorRegistration<TContext>`, which removed ~100 `= null!` fields modules
  carried from `Configure`. `Configure` still exists as its own phase: catalogs and registries
  another module's `RegisterBehavior` reads (aura appliers, actions, blueprints before `ResolveAll`)
  must be complete before any system is built.
- **Foundation modules.** The context is built from Core's, ProcessingTier's and Blueprints' pools,
  so every build contains them (`GameModuleContext.FoundationModuleIds`). ProcessingTier's
  `Requires` on Movement existed only for `LocalTierRoster`'s wiring; the roster moved out of the
  context into the pass result, so ProcessingTier now requires only Core (still runs after
  Movement) -- which keeps the foundation small enough for test builds of a few modules.
- **Self-contained passes.** Before, one `GameBootstrapper.Build` reconfigured the *same* module
  instances N+2 times (each mod's dry run, staging, real) against the *real* World, and was correct
  only because the real build ran last. Now every pass instantiates from `ModuleFactory`s and gets
  its own World (dry runs and staging over `CreatePlaceholderMap()`), EventBus, keys and
  MathUtility. `ModValidation` and `GameBootstrapper.Build` are separate entry points for the
  future menu: validation at game start / mods changed, the build at new game / load. Found on the
  way: the staging and dry-run builds had never wired their `FloatingTextFeed`, and dry runs drew
  from the session's own MathUtility.
- **`EntityFactory` split.** `EntityBuilder` (definitions, key table, rolls) builds;
  `EntityFactory` spawns through one. The build-only constructor and its nullable fields are gone;
  `SpawnRecordRebuilder` builds into the staging pools with an `EntityBuilder` over the *session's*
  registry, so a blueprint registered after staging was built still rebuilds.
- **Settings (phase 0).** Built with no consumers: typed keys owned by a module `Id`, validated
  declarations, frozen values, failures reported rather than dropped; command-line source only
  until something needs a file. Settings may size pools, never remove a built-in one.
- **Verified unchanged.** Same headless world fingerprint as before on seeds 1, 7 and 11; headless
  A/B vs the pre-change build: `EcsContext.Update` 3.81 vs 3.81 ms/frame, no system beyond run
  spread. Subscription order moved in two places, neither observable: `LocalTierRoster` now
  subscribes after every system; the factory's `EntityDestroying`/`TierChanging` handlers before
  every system (no system subscribes to either).

### Diagnostics wired through named engine hooks

Landed 2026-09-28 (planned in six phases; the plan file was deleted once this section held it). `DiagnosticsEngine` used to reach the engine
by a separate hand-wired path per feature: a `StartupProfiler?` parameter through five build entry
points, `SystemManager.Profiler`/`EventBus.Profiler` setters, a recorder passed to
`ShellContext.LoadContent`, `AttachEcsContext` after the build, and a four-call frame protocol copied
into `GameLoop` and `HeadlessBenchmark`. See CLAUDE.md's Diagnostics section for the resulting rules.

- **Static channels, one listener each.** Unreal Insights' model: engine code emits unconditionally,
  a channel nobody listens to costs a read and a branch. An injected hooks object was rejected because
  it would have to be threaded to `EcsBuilder`, `SystemManager` and `EventBus` -- the thing being
  removed. One listener per channel (no multicast on the hot path); `DiagnosticsEngine` fans out.
  Subscribing tests are `[DoNotParallelize]` rather than the channels being `AsyncLocal`.
- **`EngineHookChannel<TListener>`** replaced phase 1's property-plus-subscribe-method as soon as a
  second channel arrived. Disposing a subscription clears the channel only if it still holds that
  listener, so a stale subscription can't unhook its successor.
- **Two ways to record a frame cost.** `EngineHooks.FrameCost(...)`, a disposable struct like
  `DiagnosticScope`, at sites that run a few times a frame (`GameLoop`'s Shell.Update, Shell.Draw and
  SpriteBatch.End rows; `ShellContext`'s per-window update and draw); before it, `GameLoop` took timestamps even with nothing listening. An
  explicit branch on `FrameCosts.Listener` in `SystemManager.Update` and `EventBus.Publish`: a wrapper
  there would enter a try/finally and evaluate its arguments (the event's cached type name, a
  dictionary lookup) on every system and every publish, even with diagnostics off.
- **The session is declared, not inferred.** Every build makes an `EcsContext`, including mod trial
  builds and the staging rebuild, so "an EcsContext was built" can't mean "a session started", and
  "first `Update`" was rejected as an inference. The host calls `BeginSession()`. It marks the context
  started only after the listener accepts it: the first version marked it before, so a rejected start
  still emitted an ending on dispose (caught by a test).
- **Benchmark closes as frame `EndFrame - 1` ends,** not as `EndFrame` begins, so a headless run that
  updates until complete simulates the same frames as before and fingerprints still match older
  builds. Windowed, the range loses the one shell Update/Draw after its last frame.
- **Things that now pause with the simulation:** memory/leak sampling and the periodic console and
  `latest.json` report (paused or menu mode), since they run off simulation frames. Headless passes
  `writesPeriodicReports: false`, so it never overwrites a windowed `latest.json`.
- **`PlayerActivityLog.BeginFrame` is gone.** The log stamps each line from the session's
  `SimulationClock` and `DateTime.Now` when it writes it.
- **New Draw row "GameLoop" / "SpriteBatch.End".** The frame's batch is `SpriteSortMode.Deferred`, so
  the final `End()` flushes everything queued since the last render-state change (usually the top
  layers). That flush was in no row before. Kept separate from Shell.Draw so Shell.Draw stays
  comparable with older runs; the draw total is the two together.
- **Startup report is nested.** `PhaseRecord.Depth`, phases in start order. `EcsBuilder` stages and
  each module's phase, `ResolveBlueprints`, the staging build and each mod's `Trial:<type>` now show
  up, where trial builds used to be one opaque "DryRunValidateMods" number. `StartupProfiler` stops
  listening at the first simulation frame, so a runtime staging rebuild isn't counted as startup.
- **A pool memory report whose range never closed is dropped** at session end with a console line,
  not written -- it would claim the whole range.
- **Out of scope, own TODO entries (both landed -- see "Named diagnostics gauges, population-aware leak detection, the Diagnostics window"):** named gauges; leak detection that compares built-only pools
  against built entities rather than every living entity.
- **Verified unchanged (phase 6).** Baseline: `93075a5` (the commit before phase 1) exported with
  `git archive` into gitignored `Log/b93` -- the scratchpad path broke Windows' 260-character limit on
  the sprite folders -- and saved as `Log/phase-benchmarks/baseline-93075a5-{debug,release}`.
  Seed 1, frames 600-3600, map 3072.
  - Headless A/B, 5 runs a side interleaved: same world on both sides (fingerprint
    `4A5360E840EEA660`), so the benchmark still simulates exactly the same frames. Debug
    `EcsContext.Update` 3.510 -> 3.511 ms/frame (0%), Release 1.267 -> 1.248 (-1.5%, inside A's
    spread); no system or `EventBus` row flagged in either. The cost with nothing listening can't be
    measured this way (a benchmark is itself the listener); the emit sites swapped an instance
    property read for a static field read, and the with-listener rows didn't move.
  - Memory A/B (Release): identical -- pools 171.8 MB, live heap 969.5 MB, same allocation and
    collection counts, no pool differing.
  - Windowed (Debug): report rows and names unchanged apart from the new `SpriteBatch.End` Draw row
    (0.026-0.048 ms/frame). Back-to-back pair: Update 4.75 vs 4.79, Shell.Draw 0.770 vs 0.760. Single
    windowed runs swung 4.2-6.7 ms on Update across four runs, so only back-to-back pairs mean
    anything; use the headless A/B for decisions.
  - Startup: same top-level phases, all within ±4%; time to stable 14.4 s vs 12.6 s (one run each).
    The report went from 100 flat to 195 nested phases. The first build to run (the staging build,
    ~123 ms) pays the JIT warm-up; the session build's stages then take ~3 ms.
  - **Found on the way:** both skill scripts matched a report by process id alone, and the memory
    A/B's baseline run reused the pid of a six-day-old run, silently comparing against that stale
    report. Both now accept only a file written after their own run started.

### Named diagnostics gauges, population-aware leak detection, the Diagnostics window

Landed 2026-09-29 (planned in six phases; the plan file was deleted once this section held it). Frame
costs said what a frame spent; nothing recorded what the world *was* while it spent it, so the "Gen-1
GC frames during a window shift" investigation had to infer GC timing and streamer depth from which
systems got expensive. See CLAUDE.md's Diagnostics section for the resulting rules.

- **Registry on `EcsContext`, frozen at `BeginSession`, cleared on dispose.** Every build has one;
  only a session reaches a listener, so a trial or staging build's gauges are never sampled. Frozen
  so the tracker sizes its arrays once; cleared so closures over the streamer and pools don't outlive
  the session. Registration is done by the composition site (`GameBuildPass.Run`,
  `WorldSessionBootstrapper`) from read-only counters the owner exposes -- the streamer knows nothing
  about diagnostics. Modules can't register gauges yet: `EcsContext` doesn't exist during
  `RegisterBehavior`; add a `BehaviorRegistration` hook with the first module that has one worth it.
- **Two kinds.** `Cumulative` gauges are stored as their change per frame (from the value when the
  tracker was built, not since launch), so "a gen-1 on frame 1843" reads directly; a mean of a raw
  counter is meaningless. `Func<double>` for every value -- all are integers below 2^53 today.
- **Frame-end sampling only**, after the frame's cost is recorded, so it never lands in a benchmark
  row. Mid-frame sampling was rejected: it needs a second emit mechanism, and what it would show
  (work done inside the frame) the streamer's cumulative gauges already give per frame. An
  intra-frame peak, if ever needed, is an owner-kept high-water mark sampled at frame end.
- **Aggregate pool gauges, not one per pool.** ~150 per-pool series would drown the report;
  `PoolMemoryReport` has per-pool detail. A step in `Pools/EstimatedBytes` marks a resize.
- **Zero allocation per sample** (`GaugeTracker`, `GaugeSeriesReport`, `GaugeHistory` -- tests assert
  it): allocating inside the range would show in the `AllocatedBytes`/`Gen0` gauges being sampled.
  Series and the 300-frame live ring are allocated in `SessionStarted`. The live ring exists
  whenever Gauges is on, headless too (a few array writes per frame).
- **Reports.** `gauges-<utc>-<pid>.json` is compact (192 KB for 3000 frames x 25 rows; indented
  would put every value on its own line) plus a `.txt` of summaries; values rounded to 3 decimals
  (`DiagnosticsReportRounding`) so float noise stays out of files. `latest.json` gets last/min/max
  per 5 s interval -- the last value alone hides a spike between reports.
- **`EntityPopulationPolicy`** is the game's split of living entities (the
  `SystemManager.SimulatedTierCount` shape): "Built" = living minus skeletons, with skeleton
  component types held by every entity. One count function backs both the policy and the
  `Entities/Built` gauge. `LeakEvaluation` (extracted from `LeakDetector` so tests build histories
  directly) compares a skeleton-type pool against living entities and every other pool against built
  entities; the heap finding needs both flat, since the heap holds both. Without it, every walk
  across a neighborhood edge flagged the built-only pools (a promotion grows them while the living
  count stays flat) and a real leak in one hid inside that.
- **Diagnostics window (F3)** replaces the 24 px strip under the map. Not a menu window: menu mode
  pauses the simulation. That exposed a `UiLayerStack.Add` bug -- an element added during menu mode
  was promoted to a menu window even when exempt, so it would have kept the game paused after the
  menu windows it opened beside had closed. Exempt elements are no longer promoted (shared fix, not a
  special case), and `UnmarkMenuModeExempt` gives a pooled window's exemption back on close. Text
  refreshes 4x a second and the layout keeps its cursor in fields (a local-function closure
  allocated per draw), so the window adds little to the allocation it shows.
- **Found on the way: the benchmark's first frame was always its slowest** (8.8-12.4 ms vs a
  4.0 ms median, Debug). The spike followed the range's start frame, not the simulation:
  `FrameRangeBenchmark.Record` returned early before the range, so its first in-range call JIT-ed
  the tuple-keyed dictionary path and grew both dictionaries from empty inside a measured frame.
  `Record` now adds each entry from the first frame and adds time only inside the range, one
  struct entry per row (one hash lookup instead of four); rows never recorded in range are left out.
  First frame now 3.7-4.5 ms. Recording is slightly cheaper, so compare against baselines saved
  after this change.
- **Don't combine `memory` and `gauges` when reading allocation:** `PoolMemoryReport`'s baseline copy
  happens at the range's first frame and lands in that frame's `AllocatedBytes`.
- **Verified unchanged.** Baseline `e78544a` (the commit before phase 1) via `git archive` into
  gitignored `Log/bhead`, saved as `Log/phase-benchmarks/baseline-e78544a-{debug,release}`. Seed 1,
  frames 600-3600, map 3072, 5 runs a side, gauges off: same fingerprint (`4A5360E840EEA660`) on both
  sides. Debug `EcsContext.Update` 4.309 -> 4.255 ms/frame (-1.2%); Release 1.447 -> 1.497 (+3.4%)
  and on a repeat 1.452 -> 1.428 (-1.7%), so noise; no system flagged in any. Gauges on vs off
  (Release, current build, 2 x 3 runs each, interleaved): `EcsContext.Update` 1.414-1.419 vs
  1.435-1.452, wall clock ~4.3 s both, same fingerprint -- sampling cost is below what these runs
  resolve. The windowed open-vs-closed Draw cost of the Diagnostics window was not measured (needs
  F3 in a live window).

### Shell composition cleanup: GameSession, views, commands, and the item-window coordinator

Landed 2026-09-29 in six phases (PLAN-shell-composition-cleanup.md). `ShellBootstrapper.Build` had
grown to ~250 lines of game rules, window-to-window wiring and admin setters, and constructor lists
kept growing because Game's API was static functions taking `ComponentManager` plus catalogs, bus and
player, so every UI element that read or acted carried all of them. See CLAUDE.md's Layers and
Presentation sections for the resulting rules. Headless seed-1 fingerprint unchanged
(`93B326D0E3582C70`) across every phase.

- **`GameSession` replaces `GameBootstrapResult`**, built by name from the build's `GameModuleContext`
  -- three positional bundles (context, bootstrap result, world session) had re-listed the same fields.
  `GameModuleContext` isn't exposed: it carries build-phase surface (registries still being filled,
  `MathUtility`, `EntityMoveSync`). `WorldSessionContext` dropped from 22 fields to 4.
- **Achievement loot-box claims live in `AchievementModule`**, fired by an immediate (not buffered)
  `AchievementNotificationDismissedEvent`: buffered events drain in the simulation, which doesn't run
  while paused or in menu mode, so a buffered claim could miss an inventory opened straight away.
- **`AdminTools`** (`Game.Admin`) holds every Admin Mode command set; `MapWindow` takes
  `AdminContextMenuOptions` as a required dependency instead of four nullable setters. The F12 toggle,
  the title sync and `GlobalState.IsAdminModeOn` display reads were left where they were.
- **Commands and views are per-session instance services over the static rules**, which stay the
  implementation because systems call them with their own pools; a service method is the static call
  with its pools bound, not a shim. Services are built by `GameBootstrapper` from built-in pools, not
  module-registered -- a module-registered service (a mod replacing `ShopCommands`) can come later
  without changing callers. `PlayerInputBuffer` moved into Game as `PlayerCommands` (it holds gameplay
  input rules: expiry, stagger drop, dodge steps); `HotbarContent`'s binding rules moved into
  `HotkeyBindingCommands`, except the Expansion-slot lock, which stays a Presentation drop-target rule.
- **Presentation types take the specific services they use**, except composition points: the item
  windows, grid and currency row share `InventoryServices` (seven services each otherwise), and
  `ShellServices` goes only to `ElementFactoryRegistry` and `ItemWindowCoordinator`. Tests build them
  with `TestInventoryServices.Over` and `TestUiInputController.Create` (the old argument lists).
- **The architecture test bans the store, not component values.** Banning `*Component` values would
  have needed stand-in structs across most of Presentation; views return component copies (a stack,
  a modifier). It scans the whole Presentation assembly, not a list, so new code can't regress;
  `InspectionWindowContent` and `DiagnosticsWindow` are exempt by name (`MapTintGrid` was until the aura field replaced it).
- **Two writes found while moving reads:** the loot window wrote `LootedComponent` directly (now
  `LootCommands.MarkLooted`), and Escape cancelled a windup with raw pools (now
  `PlayerCommands.TryCancelWindup(now)`).
- **`ItemWindowCoordinator`** (Presentation) builds the item-window controllers and holds the rules
  between them; it had no tests while it lived in the exe. `ItemWindowCoordinatorTests` drive it
  through `MapWindow`'s loot/shop click entry points, a grid's item click and `ReleaseEntity`, using
  `TestMapWindows` (the `MapWindow` builder, moved out of `MapWindowTests`). A `PresentationContext`
  needs a GraphicsDevice (`SpriteBatch`), so tests can't reuse `ElementFactoryRegistry`; they register
  the element factories they need.
- **`PointerState`** replaced the late-bound `Func`s that fed cursor text and the drag ghost, and the
  public drag properties `UiInputController` exposed only for them.
- **Found live in between: a bought item the player already carried couldn't be put on the hotbar.**
  A purchase moved the shop's stack verbatim, the grid folded the two stacks into one cell with no
  single `StackInstanceId`, and the hotbar refused those. Completed purchases merge since (see "Shops"),
  and grids no longer fold stacks (see "One cell per stack").

### Gameplay tags

Replaced the flat `Tag` enum (the plan, now deleted, landed in four phases on 2026-09-30).

- **Engine (`Engine/Tags/`):** `GameplayTag` is a 2-byte handle to a dot-separated name; the parent is
  the name minus its last segment. `GameplayTagNames` is the process-wide intern table (names and
  parents only -- which tags a build accepts is its `GameplayTagRegistry`). **Ids follow intern order,
  which follows static-initialization order, so they differ between runs: never order, save or persist
  by id.** Sort by name; save by name.
- **`GameplayTagSet`** wraps one immutable `ushort[]` (8 B), keeps the order tags were given (never id
  order), de-duplicates, and has no size cap. Build sets once (a definition, a static field), never per
  frame; queries allocate nothing. `Has` is parent-aware, `HasExact` isn't. `GameplayTagQuery` (all /
  any / none) is a shared immutable instance on definitions and shared data, never a per-entity value.
- **Registration:** `IModule.DeclareTags`, run by `GameBuildPass.BuildModules` before
  `RegisterComponents`; declaring a tag declares its parents. The built-in vocabulary is
  `Game/Tags/GameTags.cs`, declared by `CoreModule` so a tag shared between modules never forces a
  `Requires`. `ContentTagValidation` (after Configure, beside `ResolveAll`) throws on an action or item
  -- or one of its `StatModifierGrant` conditions -- using an undeclared tag, so a mod with a typo fails
  its dry run (`UndeclaredTagItemModule` fixture).
- **Combine, don't nest:** a tag has a parent only if every child always is that parent
  (`Delivery.Melee.Unarmed`). A property that applies to unrelated things is top-level and combined:
  `Magic` goes with anything, `Damage.*` is only the damage type. A fireball hit is `Damage.Fire` +
  `Damage.Blast` + `Magic`, a torch hit `Damage.Fire`; "magical fire only" is a query, not a tag.
  `Damage.Magic` (a share of a hit that is magic damage) and `Magic` (the use was magical) are two tags
  for two questions -- see "Damage types and immunities".
- **Implied tags:** `IActionActivator.ImpliedTags` (Spell → `Spell` + `Magic`, Scroll →
  `Item.Consumable.Scroll` + `Spell` + `Magic`, Potion → `Item.Consumable.Potion`, Wand → `Item.Wand` + `Magic`)
  are unioned in by `ActionDefinition`/`ItemDefinition` at construction, so every copy of a definition
  carries them, including ones never registered in a catalog. A `with` that swaps the activator kind
  keeps the old kind's implied tags. A mastered scroll's spell drops the scroll's `Item.*` tags.
- **Consumers:** `StatModifierComponent.ConditionTag` is a `GameplayTag` (`None` = unconditional),
  matched parent-aware -- a `Damage.Fire` resistance covers any `Damage.Fire.*`, the melee penalty and
  lockout cover Unarmed. `ShopComponent.AcceptedItems` is a shared `GameplayTagQuery?` (null = any).
  Presentation shows `GameplayTagRegistry.GetDisplayName` (declared name, else last segment); the
  registry reaches it through `GameCatalogs.GameplayTags`, `InventoryServices`, and the Health / Item
  Details windows' constructors.
- **Cost:** headless A/B against the enum build (2026-09-30, seed 1, frames 600-3600): same world
  fingerprint, no system beyond noise; `ComplexHealthRegenSystem` -0.3%, `SimpleHealthRegenSystem`
  -0.4%, `EcsContext.Update` -0.3%.

### Damage types and immunities

Landed 2026-12-04 (PLAN-advanced-damage-types.md, five phases). Every point of damage has exactly one type, a hit
may carry several, and everything that reacts to a type reacts to that type's share of the hit and nothing else.

- **A hit is one `DirectDamage` made of portions** (`DamagePortion(Type, Minimum, Maximum, PercentageDamage)`):
  one body part chosen, one crit roll, one dodge, one floating number, one ledger record, one
  `EntityDamagedEvent`. A portion's flat damage may leave either end out: one number alone is one amount, a
  minimum of 0 or more with a maximum above 0 a range (`MinFlatDamage`/`MaxFlatDamage`/`IsSingleAmount`).
  `DamagePortions.ProblemWith` is the one rule for a portion list (none, untyped, a type twice): the codec
  fails the record at `"p"`, and `DirectDamage` refuses the same lists in code.
- **Types are a tag domain** (`GameTagDomains.DamageType`): `Damage.Physical` (with `.Slashing`, `.Piercing`,
  `.Blunt`), `Damage.Magic`, `Damage.Lightning`, `Damage.Energy` (raw, rare), `Damage.Fire`, `Damage.Toxic` (what Poison deals, as Burning deals `Damage.Fire`),
  `Damage.Blast`. Bare `Damage` is never a type and nothing may carry it; physical is never a fallback. A mod
  declares `Damage.Void` under the `Damage` root and adds it to the domain. A definition's tags include its
  portions' types (`IEffectEntry.ImpliedTags`), so tag rules and browser filters still see "a Fire attack".
- **`Damage.Magic` and `Magic` answer different questions.** `Damage.Magic` is a share of a hit ("magic
  resistance" reduces only it); `Magic` is the activation's ("spells hit you softer" reduces every portion of a
  spell). To be revisited when other magic systems arrive.
- **One matching rule** (`ModifierConditionTags`, `StatModifierMath`): a condition under `Damage` is matched
  against the portion's type only, parent-aware; any other condition against the activation's tags. Non-damage
  targets pass no type, so a `Damage.*` condition never matches them.
- **Order for one hit:** base per portion (roll, percentage, x Magnitude) -> the ability bonus added once to the
  hit and split back by each portion's share of the flat rolls (the first takes it all when none has one; a
  percentage of maximum health takes no share, so a preview splits it as the hit does) -> Outgoing per portion -> one crit for the hit -> immunity per
  portion (zeroed) -> Incoming per portion, where each resistance (negative multiplicative) is its own factor, so
  resistances multiply and only immunity reaches 0. Then the portions are summed and land as one hit. Nothing
  rounds before the health write: every amount is a float, and only the display rounds, once per hit. The
  resistance rule is interim, until TODO "Damage mitigation (armor)".
  Most actions deal several types, so each per-portion step is one walk for the whole hit, not one per portion:
  Outgoing (`StatModifierMath.GetEffectiveValues` over the portions), immunity (`Immunities.FindStoppedDamage`) and
  Incoming (`StatModifierMath.GetIncomingDamage` over the portions) each read the entity's modifiers or immunities
  once, matching a condition that isn't a damage type once for every portion; up to 16 portions use the stack.
- **Immunities are named content**, never inferred: an `ImmunityDefinition` (Guid, name, description,
  `DamageTypes` parent-aware, `StatusEffects`) in `Immunities.jsonl`, `ImmunityCatalog` with session-local ids,
  fixed for the session like an aura. Fire stops fire damage and Burning, Toxic toxic damage and Poison,
  Electrical lightning damage and Paralysis, Physical all physical damage, Energy energy damage. They replaced
  status-effect immunity: `ImmunityComponent` (Multi pool: a held instance per toggle key, else one per immunity and
  grantor, numbered by `Instance` so each is a timer of its own, a second grant by the same grantor extending it), `Immunities` (`IsImmuneToStatus`, the damage check in `DamageImmunities`),
  `ImmunityGrant` (an `IReversibleEffectEntry`). A blueprint declares its immunities on the definition
  (`Immunities`), never in `Build`. A hit an immunity stops entirely lands nothing and publishes
  `DamageImmunityBlockedEvent` (logged `BLOCKED`); a refused status publishes `ImmunityBlockedEvent`.
- **Display** is a line per portion, coloured by its own type (Item Details, "Effect text"); an immunity's tooltip
  lists the damage types it stops on one line and the status effects on the next (`EffectFormatting.DescribeImmunity`).
  The Health window shows an immunity held several times (a race's, a potion's, a toggle's) as one row with its
  longest-lasting instance's time (`HealthView.CopyImmunities`); hovering it lists every source and its own time left,
  longest first (`HealthView.CopyImmunityInstances`, `HealthWindow.BuildImmunitySourceRows`) -- the non-stacking
  buffs of other games, with the sources in the tooltip; one grantor (`ImmunityComponent.GrantorId`, the granting
  definition, whoever used it) holds one instance ("Buffs from one definition never stack"). A blocked hit shows "Immune" where its number would be
  (`FloatingTextKind.DamageImmune`), and a refusal is announced once per application (`EffectSequence.ApplyEntry`): lava
  whose fire damage and Burning are both refused shows one "Immune".
- **Content as of 2026-12-04:** Magic Missile Magic + Energy (+ a little Blunt); Lightning Bolt Lightning;
  Fireball and Wand of Fireball Fire + Blast, about 60/40; Quick and Power Attack Physical.Blunt (races' overrides
  name the portion they override by type, `ActionOverrideEffects.OverrideFlatDamage`); Volatile Concoction Blast +
  Fire + Poison; Ghost immune to Physical, Fire and Poison; shrines to Fire, Poison and Electrical; Draught of
  Dampening (Energy) and Vial of Warding (Fire, Poison) last 5 minutes.

### Buffs from one definition never stack (2026-12-24)

`PLAN-non-stacking-buffs.md`. Drinking one potion twice used to hold its modifier twice; now it renews it. Different
things still add up, and no record has to ask for either.

- **The source is the definition, by Guid.** `EffectContext.GrantorId` is required, so no applier can forget it. It is
  separate from `Source`, which stays the credit and the name a tooltip shows. `Source` was the key before, and was
  wrong three ways: two casters of one buff stacked it, two definitions sharing a name counted as one, and an aura,
  whose credit moves with its strongest contributor, had to opt out.
  - A scroll's grantor is its spell for what the scroll casts, and the scroll for its own activation effects.
  - An overridden action and a wand short of charges keep their Guid, so each is one source with its original.
  - A chained effect keeps the grantor of what triggered it.
- **One modifier per grantor, target, operation, polarity and condition tag** (`StatModifierEffects.ApplyOrRefresh`).
  Strength is the magnitude's size: a stronger grant replaces the held one whole, a weaker one changes nothing, and an
  equal one keeps the later expiry and credits the latest user. A renewal therefore never shortens a buff.
- **One definition can't grant the same modifier twice** (`StatModifierContentValidation`, per record in
  `ContentChecks`): only one of them would hold, so the record fails at its line and column.
- **What no effect grants always adds.** Races, classes and injured parts use `StatModifierEffects.Apply`, whose
  modifiers hold `Guid.Empty`, which matches nothing.
- **Immunities use the same key** (`ImmunityComponent.GrantorId`; a blueprint's own immunities use its Guid). They have
  no strength, so a second grant only keeps the later expiry. What a toggle holds is known by its held-grant key.
- **Content:** the `"st"` key is gone, and `CoreModule`'s content version is 5. A record still holding it is refused.
- **Cost** (headless Release A/B, seed 1, frames 600-3600, same fingerprint `B429C309C924FE39`):
  `EcsContext.Update` 1.295 ms/frame before and 1.297 after, inside the run-to-run spread. The 16-byte Guid adds 6.0 MB
  to a 683 MB heap (immunities 4.8, modifiers 1.3). A 4-byte session handle would save about 4.5 MB of that and need a
  table and a persistent form for snapshots, so the Guid stays.

### Auras, terrain contact, Healing Shrine, Holy Ground

Landed 2026-10-01. The healing aura was the second aura effect after lava's Burning; the work made
auras, terrain contact and the glow generic enough that it is content.

What was built:
- **Auras are their own definitions**, not status effects. `AuraDefinition` (Guid, name, glow colour,
  its `Effects`) in `AuraCatalog`, registered by the module that owns each: Burning and
  Poison (`StatusEffectGrant`, topping up), Healing (`DirectHeal`), Light (glow only; the fake
  `StatusEffectType.Light` is gone). A source is an aura id and a strength.
- **One aura field.** `AuraField` holds where every aura reaches and derives the glow from the same
  totals; `MapTintGrid`, its store-access exemption and `AuraSourceAddedEvent` are deleted.
  `AuraSystem` observes the source pool for adds and keeps where each entity source is in the field.
- **Terrain contact is a list of effects** (`TerrainContact`), applied on stepping on and at an
  optional repeat. `ContactDamage*` became `TerrainContact*`. The effects are the shared `Effect`
  lists (`Game.Effects`), not a vocabulary of their own: the first version had `ContactDamage` and
  `ContactStatModifier`, hand-written copies of `DirectDamage` and `StatModifierGrant` that a new
  terrain behaviour would have had to keep adding to.
- **`StatModifierEffects.ApplyOrRefresh`**: one modifier per source, its expiry replaced (since 2026-12-24 one per
  granting definition, keeping the later expiry: "Buffs from one definition never stack").
- **One effect vocabulary** (`Game.Effects`): auras and terrain contacts hold
  the same `Effect` lists actions and items do. Decisions: no source entity means no crit, no
  ability bonus and no Outgoing modifiers; an aura's effects are attributed to the aura
  (`ActionSourceKind.Aura`), not to a source of it; an aura's strength scales amounts only, chosen
  per aura (`AuraMagnitude`); nothing caches whether an entity can be affected -- every tick tries
  again, and a refused tick is reported once per stay; stacks land through
  `IStatusEffectApplier.ApplyStacks` in one call. The aura grid no longer clips a source's reach on
  an unbounded map, so adding and removing one always mirror each other across window shifts. The
  entity-level Burning display shows the highest stack among the entity and its burning parts.
- **Body-part targeting is explicit** (`BodyPartTargeting`). A burn used to land on a body part because
  the entity happened to hold a terrain contact exposure, which tied what an aura did to where the
  entity stood and to the contact dealing damage. Now the granting entry names the part and
  `BurningApplier` knows nothing about terrain. Lava's contact holds 8 stacks on the ground-contact
  part and deals its damage there; lava's aura tops a random part up to its strength each tick, so
  an entity near lava accumulates burning parts -- deliberately far more dangerous than before (a
  goblin standing in lava dies in two to four seconds).
- **Content:** `HealingShrine` (100 health, strength-16 healing aura, half damage, no fire damage,
  immune to Burning, Poison and Paralysis), one per 1,000 Ground cells plus one by the spawn; Holy
  Ground (strength-8 healing aura, 10% damage reduction for five minutes), one cell by the spawn.
- `IStatusEffectAuraApplier` and its registry lost "Aura" from their names: actions use them too.

Decisions:
1. **Glow colour belongs to the aura, not the source.** It is what lets the glow be read from the
   gameplay grid: a cell's tint is the auras' colours weighted by their strength there. One source may
   carry several auras, each with its own reach and colour. Since 2026-10-13 (epic child 2) the blend is
   Presentation's: Game reports power per aura per cell through `AuraView` (`GameViews.AuraView`),
   with each aura's colour as content, and `AuraGlowBlend` mixes them; `AuraField.TryGetGlow` is gone.
   `AuraGlowBlend.BeginPass` reads each aura's colour once per render of the glow cache, so a replaced
   definition shows on the next render, which the field's `Version` moving starts.
2. **Every aura applies on its one-second tick only**, never on entering range -- Healing, Burning and
   Poison alike. Decided for healing (stepping in and out would heal faster than once a second) and
   applied to all for one rule. A fast or lucky entity crosses an aura untouched. This reversed
   grant-on-entry.
3. **Heal amount is the strength at the cell, flat, and overlapping healing auras add.** On a
   creature with body parts the whole amount goes to its most damaged part (regen's rule). Split
   evenly across parts, most of it landed on full parts and was lost, and the floating text -- the
   change in displayed health -- almost never showed.
4. **Holy Ground's blessing is granted on stepping on and every second while standing.** That is the
   pattern for any buff or protection tied to an area or terrain: a repeating contact refreshing a
   timed modifier.
5. **Shrines never move, may stand on lava, never on walls**, and are fixed per neighborhood: rolled
   from the layout seed with their own sequence, so a revisit finds them where they were and no
   creature's roll shifts.
6. **Every contact hit lands on the terrain's body part or the bottommost one.** Lava's repeat hits
   used to land wherever `HealthDamage` picks by default.
7. **A status-effect immunity does not stop contact damage**: the Vial of Warding blocks the burn,
   not lava's hit. Fire immunity that covers both is a 100% `IncomingDamage` reduction conditioned on
   `Damage.Fire` plus Burning immunity, which is what the shrine has.
8. **An aura definition lives with its source; no module registers one.** The first version had
   `BurningAura`, `PoisonAura`, `HealingAura` and `LightAura` classes, each registered by a module,
   named by Guid from the content that radiated them and checked by `AuraContentValidation`, with a
   `HealingAurasModule` existing only to register an aura and the shrine together. That doesn't
   scale to the number of auras real content will have, and it stops an aura being made at runtime.
   Now lava, Holy Ground, the shrine, the Toxic Idol and the torch scroll each declare their own,
   sources hold the definition itself, and the build fills the catalog from the content
   (`AuraContentRegistration`). Holy Ground and the shrine have separate healing auras, so standing
   in both is two ticks a second rather than one tick of their sum -- the same healing.
9. **`AuraField` holds no component pool**, so `GameModuleContext` can build it without making Auras
   a foundation module. Terrain auras are the field's; entity sources are `AuraSystem`'s to place.
10. **Nothing unsimulated gains an exposure**; an entity is exposed when it resumes. Before, a
    stationary entity whose neighborhood became simulated was never exposed.

What went wrong, and what it taught:
- **Spawn order decides what pools cost.** Random shrines planned a row at a time had ids interleaved
  with the creatures', so their components touched every page of four pools' entity indexes: +31 MB
  of pools for 9,000 shrines and the aura system 18% slower. The slowdown was cache pressure, not
  aura logic -- two experiments with healing disabled still showed it. Planning a neighborhood's
  shrines first, in batches of 64, took it to +7.5 MB and no measurable frame cost. Recorded as a
  rule for the real generator in TODO.md "Real map generation".
- **A second aura costs every move a lookup.** With Healing in the field beside Burning, each move
  checked two auras. A coverage bit per cell (`NeighborhoodBits`) settles a move that is in no aura;
  a move inside one still pays a hash lookup per aura.
- **The world fingerprint hashes component type names**, so a rename changes it with no change in
  behaviour. Compare every pool's count and distinct values between builds instead
  (`Invoke-MemoryReport.ps1`) when a phase renames a component.
- **Building the field before the startup heap compaction** raised peak working set by 210 MB. It is
  built after it, under its own startup scope ("Aura Field Build"). It is built from the radiating cells
  population's plans listed (`AuraField.EnsureBuiltFrom`), not by reading the map for them (290 ms of 1.7 s); terrain
  announced as changed before it is built makes it scan the map after all, and `EnsureBuilt` alone always scans.
- **The skeleton guard caught a real bug**: a source placed in a frozen neighborhood re-checked the
  exposures of the unbuilt creatures around it.
- **Shrine planning took 125-210 ms on the worker** until its rolls moved from `new Random(seed)` to
  `SeededRandom` (4.8 ms). The first walk on that build had a 54 ms frame with a gen-2 collection;
  the walk after the fix had neither. Not proven to be cause and effect.

Measured, final build against the build before the work (2026-10-01, seed 1, frames 600-3600, map 3072):

| | Before | After |
|---|---|---|
| Headless Release, whole update (`ab-20261001-153812.json`, 5 runs, spread 3.9%) | 1.4473 | 1.4759 ms/frame (+2.0%) |
| ... aura system | 0.2901 | 0.3141 (+8.3%) |
| ... terrain contact system | 0.0308 | 0.0330 (+7.1%) |
| ... MovementSystem / BurningSystem | 0.1953 / 0.1491 | 0.1999 / 0.1362 |
| ... worst frame | 4.6-6.0 ms | 6.5-8.8 ms |
| Headless Debug, whole update (`ab-20261001-153450.json`, 3 runs) | 4.1099 | 4.1755 (+1.6%) |
| ... aura system | 0.7290 | 0.8013 (+9.9%) |
| Windowed Release: update / `MapWindow` draw / worst frame | 2.55 / 0.61 / 21.1 ms | 2.11 / 0.41 / 7.3 ms |
| Memory: pools / live heap / peak working set | 171.8 / 969 / 1,419 MB | 179.4 / 1,002 / 1,464 MB |
| Entities at start / built | 654,259 / 73,210 | 663,205 / 82,524 |
| Startup: session setup + presentation + shell | 2,561 ms | about 2,350 ms |
| Window shift walk: mid-load worst frame | 21.31 ms | 20.83 ms |
| ... loads done, worst frame | 14.37 ms | 8.37 ms |

Nothing is flagged by the benchmark's rule. The refactor alone (through Holy Ground) was within a few
percent everywhere and removed a grid, a terrain scan and 190 ms of startup. The aura system's 8% is
the second aura's lookup on moves inside an aura; the memory is 9,300 shrines and their aura's reach.
The windowed figures are one run each, hours apart, so they show direction only. Open items are in
TODO.md "Aura follow-ups".

#### Aura stage 1: source-move scans, source names, planning rolls (2026-10-02)

What changed:
- **A cell's occupants are read as a span** (`IMapQuery.GetOccupantEntityIdSpanAt`), valid until that
  cell's occupants change. A reader that runs open-ended code per occupant copies first
  (`ActivationEffectResolver`, `ProcessingTierSystem`, `TerrainContactSystem`): a stale span fails
  silently where the old list threw. The frame's moves are read the same way
  (`FrameEventBuffer.ItemSpan`).
- **A source is scanned by its own reach, and a move scans only the cells that changed sides.** An
  exposure can end only where the source's old diamond covered and its new one doesn't, and start
  only in the reverse: about `2R + 1` cells each way for a one-tile step instead of the whole
  diamond. The whole diamond is scanned when a source is added, removed or first placed, and when its
  last placement exposed nobody because it wasn't simulated then (`SourcePlacement.ExposedOccupants`).
  `AuraField.MaxScanRadius` and `SourceSplatting` are deleted. (Since 2026-12-16 walls stop auras, and a tile in both
  diamonds may be seen from one place and not the other, so a move scans both whole diamonds again: "Field of view and
  darkness".)
- **A resync adds each source at its new position before removing it at the old one.**
  `NeighborhoodBits` drops a neighborhood's coverage bitmap when its last bit clears, so the other
  order freed and reallocated 393 KB on every step of a neighborhood's only source. Found by the
  zero-allocation test, not by review.
- **Sources have names** (`ActionSourceNaming`, `GameViews.ActionSourceNaming`): an entity's recorded
  name, a terrain's or an aura's `Name` read by id at display time, or the kind. The Health window
  shows the Ability Score window's source popup for stat-modifier and status-effect rows
  (`IStatusEffectDisplay.GetSource`); a row whose effect records no source has no popup. Both windows
  read the cursor from `PointerState`.
- **Layout and population roll from `SeededRandom`.** Planning one 1024x1024 neighborhood went from
  109 to 87 ms (Release, tiered compilation off, median of 9); a roll is 4.2 ns against 6.8. The
  saving is per roll, about 8 million of them a neighborhood. **Every world for a given seed changed**
  (seed 1 ends frames 600-3600 at fingerprint `A66729EC8E9FEBC4`), so benchmarks saved before this
  are a different world; the default A/B baselines were re-recorded. The 110 ns-a-roll anomaly once
  seen in the shrine loop did not appear in either pass.

Measured (headless, seed 1, frames 600-3600, 5 runs a side, against the commit before the work, before
the planning-roll switch):

| | Before | After |
|---|---|---|
| Release, whole update (`ab-20261002-161607.json`) | 1.9065 | 1.8001 ms/frame (-5.6%) |
| ... `TestCombatBehaviorSystem` | 0.6014 | 0.5211 (-13.3%) |
| ... `ProcessingTierSystem` / `TerrainContactSystem` | 0.0211 / 0.0575 | 0.0185 / 0.0536 |
| ... `AuraSystem` / `DeathSystem` | 0.5075 / 0.0071 | 0.4991 / 0.0069 |
| ... worst frame | 7.1-10.2 ms | 7.3-8.9 ms |
| Debug, whole update (`ab-20261002-161332.json`) | 5.3308 | 5.3125 (-0.3%) |
| Allocated over the range (one run each) | 229.7 MB | 204.2 MB |

The aura system is flat because the benchmark world has almost no moving sources; the scan work shows
only where one moves. The two builds end in different worlds, cause not established. `DeathSystem`
did not fall, so the removal scan a dying source pays is not what raised it, and neither is the death
count (TODO.md "Aura follow-ups"). Unloading a neighborhood with its shrines is covered by a
teleported walk through the whole session (`AuraEvictionWalkTests`): the field afterwards matches one
built from scratch across the border.

### Aura scaling: strongest wins, pulses for moving sources, one tick per target (2026-11-27)

`PLAN-aura-scaling.md`, built from the aura stress benchmark (`AuraStressTest`: every built creature radiates a random
small, medium and large aura of 14 effects; `--setting=AurasModule.StressAuraCreaturePercent=N`, passed by the benchmark
script's `-ExtraArguments`). The rules, each in CLAUDE.md's Auras section:
- **Strongest wins.** Where sources of one aura overlap, the strongest one's value applies; sources never add. The field
  (`AuraTotals`, `ushort` per cell) holds maximums: adding raises cells, and removing or moving a field source clears the
  cells it held and raises them again from the sources still reaching them (`AuraSourceIndex.CollectIn`, terrain read
  from the map). A source reaches only the tiles of its diamond it can see (walls stop auras, since 2026-12-16: "Field of
  view and darkness"), so a move takes the source out and puts it back whole. An unloaded neighborhood is recomputed,
  with a band one reach wide, on `NeighborhoodUnloadedEvent` -- nothing happens per `TerrainUnloadingEvent` row.
- **Field or pulse, by whether the carrier can move** (`AuraPulseSources.IsPulseCarrier`). Terrain and sources on
  entities that can't move are in the field; the rest pulse (`AuraSystem`): every 60 frames at Local, 240 at
  Neighborhood, none frozen, the first staggered across the period on a 512-frame ring (it must exceed the 1.5 periods
  `FrameDeadline.AfterStaggered` reaches, or carriers fall off the schedule -- the prototype lost 40% of them that way),
  at once on a tier change. A pulse writes the strongest value and its credit onto each target's exposure, live for
  the period plus one frame. A record therefore always lasts until its source's next pulse, whichever way the tier
  changed; the pulse at once matters only for a carrier rising to Local.
- **One tick per target** (`AuraExposureTickComponent` on a `PackedTimerWheel`); exposures are records with no timer.
- **A large entity is in an aura, or on a terrain, wherever any tile of its footprint is** (`PowerReachingFootprint`;
  `TerrainContactExposureComponent` is one per (entity, terrain)). Found in Phase 1's check: both read the origin tile.
- **Accepted, not fixed** (each fix costs performance): a pulse source's effect lingers up to a period after it is turned
  off or its carrier leaves, and a weaker source takes over only once the stronger one's record runs out.
- Drawing and inspection read the field and the pulse sources alike: `AuraView.PowerAt`/`CopyAurasAt`/`VersionAt`, and
  the glow from `CopyPulseSourcesReaching`, laid out once per rebuild by `AuraGlowBlend` and folded into the glow
  texture's version (`MapRenderer.GlowVersionOf`).

**Timer wheels reuse their slot lists** (`TimerWheel._spareSlotLists`): a drained slot hands its emptied list to whichever
slot needs one next. Each of the 4,096 slots used to grow a list of its own the first time its frame came round, so the
first 68 s of any session -- every benchmark range -- allocated a fresh list a frame for every wheel (burns, poison,
auras, cooldowns): 27 -> 3 KB a frame without stress, 187 -> 8.5 KB at 100% stress, no gen-0 collection in a 3,000-frame
range without stress, worst frame about 6 ms where it was 10-16.

Measured (headless Release, seed 1, frames 600-3600, A/B against the build before the plan; the machine read ~35% slower
on 2026-11-27 than on 2026-11-26, so the relative figures are the ones that hold): 100% stress -56% (23.5 -> 9.8 ms a
frame on 2026-11-26), 50% -53%; without stress +7% overall and +17% in AuraSystem, most of it gameplay (strongest-wins
lava burns creatures less deep in a field, so more stay alive and exposed: +4.5% ticks, +13% effect cost), worst frame
11-13 -> 6-8 ms. Aura totals 650 -> 56 MB at 100% (110 -> 56 MB without). Windowed at 100% the game keeps real time: 11.7
ms update, 0.70 ms draw.

**The stress benchmark picks from the content since 2026-12-08** (`PLAN-workshop-edit-auras.md`, Decision 9): its 42 code-built
auras are gone, and each creature radiates three different auras of `Auras.jsonl` (12, five of them glow-only or
healing). New baseline (headless Release, seed 1, frames 600-3600, 100%): 8.15 ms a frame, `AuraSystem` 5.70 -- not
comparable with the figures above, which stressed 42 distinct auras. Fewer distinct auras means fewer exposures per
creature, so `AuraSystem` fell (20.9 -> 5.7 against the last saved run); the shipped mix is heavier in Burning,
Poison and the null zones, so `PoisonSystem`, `BurningSystem`, `BodyPartBurningSystem` and `DisabledActivationSystem`
rose; nothing damages directly, so deaths and `AuraSourceRemovedEvent` all but vanished.

Measured and left: a per-chunk list of the field's auras for `StartExposures` (0.07 ms a frame without stress, 0.2 at
100%: not worth it now that only stationary auras are in the field); pulse scans on workers (~3.9 ms at 100%, ~0 without
stress) wait for `PLAN-multithreading.md`'s fork-join, workers scanning and the main thread writing records in order.

### Entity relationships

Landed 2026-10-09 (`Engine/ECS/Relationships/`); the rules are in CLAUDE.md's ECS section. Researched
against Bevy (`Relationship`/`RelationshipTarget`, `linked_spawn`), Flecs (pairs, `OnDeleteTarget`
cleanup traits, `Exclusive`/`Acyclic`), Unity Entities (`Parent`/`Child` plus a separate
`LinkedEntityGroup`) and Unreal Mass (relation entities, `FRelationTypeTraits`).

- **Link vs credit.** Every cross-entity reference was audited. Only aura anchors' owner key was a live
  link (cleanup on both ends, a reverse lookup by scanning every anchor), so only it converted
  (`AuraAnchorOwnerLink`). Kill/damage credit and effect sources must outlive what they name; a loot
  owner's claim and a windup's marked target are short-lived and already define what "gone" means; UI
  selections, footprint and tier membership are state about one entity, not a link (TODO.md
  "Component lifecycle hooks and observers").
- **Decisions.** The target side is an engine-only Multi pool, not a private index, so inspection, memory
  reports and paging treat it like any pool. Sources are destroyed before the target's
  `EntityDestroying` handlers (Bevy's order). One target per source per type: a group with state of its
  own is an intermediate entity (a party), and a per-pair link with data (threat, reputation) would get a
  non-exclusive option only when one needs cleanup or reverse queries. `UnlinkReason` doesn't tell an
  unload from a death.
- **Why the source keeps a key and the target side ids.** The link is what a save persists, so it holds
  the key; the target side is the relationship's own and removed before an id is released, so ids are
  safe there and it rebuilds from the links on load. The relationship also keeps each source's resolved
  target id per page, because a removal (the value is gone after `EntityRemoved`) and a retarget
  (`ComponentChanged` sees only the new value) both need the old target, and resolving a target
  shouldn't cost a key lookup.
- **`PackedComponentPool.ComponentRemoving`** was added for this: the hook reports the link being removed,
  which `EntityRemoved` fires too late to read.
- **A write straight to the link pool with a bad key** is checked by the observer after the value is
  stored; a refusal removes the link (the source is left unlinked) and then throws, so the pool and the
  target index never disagree. The removal is safe there because every pool write raises
  `ComponentChanged` as its last step and the throw ends the write. `Link` checks first, so its refusal
  leaves nothing behind, and hands the observer the target it resolved, so a link is checked once.
- **Nothing can be linked to an entity being destroyed.** The set of entities inside `DestroyEntity` is
  `ComponentManager.DestroyingEntityIds` (one set: `EntityManager.IsDestroying` reads it too), and a target
  in it is refused. Without that, a link made from an `EntityDestroying` handler, after the target's
  sources were detached, was dropped silently with the target's components and left the source pointing
  at a recycled id.
- **`SourceUnlinked` hands each handler a copy of the link.** A handler may destroy other entities, other
  sources of the same target included (the target-destroying loop skips any source already detached), and
  whatever that destroy writes can move the link pool's dense storage under a reference.
- **No back-reference to `EntityManager`.** The first version had `EntityManager`'s constructor attach
  itself to the registry (late-bound, with a "no `EntityManager` yet" throw and a one-manager rule that
  broke a test helper). Now the key table lives on `ComponentManager` (`Keys`; `EntityManager.Keys`
  reads it), the registry hands `DestroyEntity` the sources to destroy as keys (destroying one can
  destroy another on the list first) and reads the set of entities being destroyed from `ComponentManager`, and
  `DestroyEntity` detaches the entity's own links explicitly before `RemoveAllComponents`, so a link
  removed outside a destroy is always `Unlinked`. The key table went on `ComponentManager` rather than
  being created first and handed to both because 156 sites construct a `ComponentManager`.
- **Anchors:** an owner's destruction now destroys its anchors in the same destroy instead of
  "sources now, entity next frame"; `AuraAnchorEndingSystem` stays for a last source removed inside a
  timer callback. `EndHeld` walks the owner's sources instead of every anchor.
- **Cost:** headless A/B against the commit before (Debug, `pre-relationships` baseline):
  `EcsContext.Update` +0.6%, inside the baseline's own spread; no system beyond the noise. Re-measured
  without the back-reference (5 runs per side): +1.6% against a 3.2% spread, `DeathSystem`,
  `NeighborhoodStreamer` and `ProcessingTierSystem` within noise. The world fingerprint differs only
  because it hashes pool names and two pools are new.
- **Hierarchy lookups** (`RootOf`, `CopyDescendantEntityIds`) were built ahead of a consumer, for an
  `Acyclic` type only (any other throws: its chains needn't end). Building them exposed a gap in the
  depth cap: it counted only the links above the new source, so attaching a node that already had
  children could exceed `MaximumDepth`. The check now adds the longest chain below the source
  (`LinksBelow`), and runs only when the target changes, not on every data write to a link.
- **The depth and cycle checks are per type**: a chain built across two relationship types is never
  checked at link time. It still ends when destroyed (an entity already being destroyed is only
  detached). A long non-acyclic `DestroySources` chain cascades recursively, one stack frame per level;
  nothing needs one, and the cascade could be made iterative if something does.

### UIEngine: the window framework out of Presentation

Landed 2026-10-14 (`PLAN-presentation-uiengine-split.md`, child 4 of `EPIC-sprites-ui-engine-and-dev-tools.md`; started ahead
of child 5, the IDE shell, by choice). `UIEngine` is a project of its own that references only Engine, SpriteFormat, FNA and
FontStashSharp; Presentation, the exe and Tests reference it.

- **Where the line is.** A type goes to UIEngine if a non-game tool would want it unchanged: `Element`, `Window` and the
  controls, layers, `UiLayerHost`, `UiInputController`, tooltips, context menus, fonts, sprite drawing by name
  (`SpriteManifestResolver`, `SpriteSheetService`, `TerrainSpriteSet`, `SpriteOrGlyphRenderer`), and the bootstrapper
  (`UiEngineBootstrapper`/`UiEngineContext`). A type that names a game concept stays in Presentation even when it touches
  no Game type: `InventoryItemStackCell`, `HotkeySlotLayout`, `ToggleActiveMarker`, `TargetSchematicElement`,
  `InspectionWindow`, the map renderer. Before the move a scan followed every type reference between Presentation files to
  Game; the framework reached it through only four seams, cut first.
- **The four seams.** The manifest resolver's two `Resolve(...)` overloads over Game view records became extension methods
  in Presentation (`MapVisualResolution`, beside `MapVisual`). `SpriteOrGlyphRenderer` dropped Game usings it never used.
  `PointerState.ContentDrag` became `ContentDragState` with an opaque payload. `UiInputController`'s game half moved behind
  hooks (next bullets).
- **Content drag is UIEngine's, its meaning the game's.** The controller owns the gesture: capture on press, the tap
  threshold, the ghost's delay, skipping the origin's click once the drag is real, ending the drag on every release. What a
  press picks up is the nearest `IContentDragSource`'s from the pressed element or window content up, or that of an
  element given one (`Element.DragSource`: a list row, pressed on its name or icon). What a drop means is a list of
  `IContentDropHandler`s, tried in order until one claims it; any of them may refuse a drag before it starts (`AllowsDragStart`), which is where a rule
  that needs world state lives (the shop-open stage check, a shop's own Gold) -- a source's own rules stay on the source.
  The game's payload is one record, `DragPayload`; its handlers are `InventoryTransferDropHandler` (the Trade/Shop/Plain
  resolver chain, unchanged inside) and `HotbarBindingDropHandler`.
- **Everything else the game does with raw input is an `IUiInputHandler`**, one small handler per concern with only
  required dependencies: a `KeyPressInputHandler` (UIEngine) per hotkey -- U/I/O/F3, and T for the targeting mode --,
  `AdminModeInputHandler` (F12), `ComparisonInputHandler` (items' and actions' compare modes), `HotbarInputHandler` (the hotbar's hover summary) and
  `ActivationRefusalInputHandler` (the refusal cursor). It started as one `GameInputHandler` with every controller
  optional, which existed only so tests could leave them out; split, a test registers only the handlers it exercises
  (`TestUiInputController`) and nothing is nullable. Handlers receive an `Element`, never the internal
  `ElementInteraction`. What the cursor is over is resolved once a frame by the controller's own hit test (re-run only
  when the mouse moved) and handed to `OnPointerUpdate`, `IsInputRefusedAt` and `IsDropRefusedAt` as the hovered
  element -- before, each handler scanned the StaticHud and Base layers for the hotbar or map itself, three times a frame,
  ignoring whatever was drawn over them. A handler needing one specific element (the hotbar) gets it at registration;
  `OnRelease` keeps a hit-test delegate for the release point. The hooks' members have default bodies, so a drifted
  handler signature compiles silently as an unrelated method -- `InputHookImplementationTests` fails one. Escape, focus,
  menu mode and the context menu stay the framework's.
- **The hotbar answers the cursor's questions cheaply.** `HotbarContent` keeps its slot rectangles, rebuilt only when
  its content origin or unlocked Expansion slots change, and remembers its last `TryGetSlotAt` answer (asked by the
  refusal cursor, the hover and a drag's refusal each frame); the old `yield return` walk allocated an iterator per
  call. `IsSlotBound` and `TryGetSlotBlocker` answer "is it bound" and "why is it blocked" without building summary
  text, which the hover check and `HotbarController.UpdateSummary` used to build every frame a slot was hovered or
  armed; the text is now built only when the popup changes.
- **The layer loop left the exe.** `UiLayerHost` loads, updates and draws every layer bottom to top with the menu-mode dim
  and its exempt elements, reading the render services from `ElementPoolService` -- which removed `ShellContext`'s
  duplicate `GraphicsDevice`/`SpriteBatch`/unit rectangle (deferred since 2026-08-20). Frame-cost row names are unchanged.
- **Mixed tables split by reader.** A field the framework reads stayed in `WindowPalette`/`FontChrome`; the rest moved to
  `GameWindowPalette`/`GameFontChrome`. `ResourceBarValueText` (the "cur / max" text a `FractionBarElement` draws, kept
  in a `KeyedCache` by each bar) is UIEngine's; how health and mana round before it is the game's (`ResourceBarRounding`).
  One resource bar, three hosts (2026-11-25): `ResourceBarRenderer.Draw` is the outline, inset fill and ticks, and
  `DrawFill` the same without ticks (the map's per-entity bars); `ResourceBarValueLabel` holds the centred text with its
  text, size and font caches, used by `FractionBarElement` and the HUD bars. The HUD health and mana bars are one
  content, `PlayerResourceBarContent` (`ForHealth`/`ForMana`), differing only by a private source (totals, how current
  rounds, palette, hover content and its size); a third resource (Soul Essence) is another source.
- **Subclasses outside UIEngine get hooks, not state.** `InspectionWindow` sized its minimized bar by writing `Element`'s
  internal state objects; it now calls `Window.ApplyMinimizedSize(headerWidth, windowWidth)`, which `Window`'s own
  `RecalculateMinimizedSize` uses too. Members Presentation already used became `public` (`Element.FontService`,
  `ElementPoolService`, `LabelRenderer`, `SetBounds`, `WasKeyPressed`, `Window.BuildTitleButton`,
  `UiInputController.DoubleClickWindowFrames`, `WindowPalette`, `WindowChrome`); `SettleScrollbarsOutsideMeasure` became
  `protected`.
- **Tests.** Framework tests and their helpers (`TestFonts`, `TestSprites`, `TestElementPoolServiceFactory`) live in
  `Tests/UIEngine`, namespace `Tests.UIEngine`. `UIEngineArchitectureTests` holds the dependency rule. Every class that
  touches `TestFonts` must be `[DoNotParallelize]` -- `MapRendererTests` and `WindupTelegraphTests` weren't, and the shared
  FontStashSharp atlas threw under parallel access once the moved tests changed the scheduling.
- **Measuring text allocates nothing per call.** `ITextMeasurer.MeasureWidth` takes a `ReadOnlySpan<char>`, so
  layout (`TextLayout`, since 2026-12-01) measures words, prefixes and lines as spans of the original text (word-wrap no longer slices a string
  per word; truncation's binary search no longer slices one per probe). FontStashSharp measures only a `string` or a
  `StringBuilder` (no public span or `StringSegment` overload -- checked against the installed package), so
  `FontStashTextMeasurer` copies the span into one reused `StringBuilder`. `FontService.GetTextMeasurer(font)` hands out
  one measurer per font, kept. `ITextMeasurer` gains a member only when Engine code needs one -- everything else UIEngine
  does with a font uses `SpriteFontBase` directly.
- **Text is built when what it shows changes, never per frame.** Two halves. The framework's text sinks skip unchanged
  input: `TextWindow.UpdateText` returns at once on equal text (a subclass whose other content changes its size calls
  `RelayoutText`), and `Tooltip.ShowNear` re-lays-out only when its text, title, rows (compared by value, copied into a
  list it owns) or sizing changed, and moves only when its position did. Text built from values -- a hover summary, a
  cost badge, a price, a truncated title -- is a `KeyedCache<TKey, TValue>` field (UIEngine): one entry, the last key and
  its value; nothing is declared ahead, the caller passes its current inputs as the key each time and the static builder
  runs only when the key differs. The key holds every input at the precision shown (`RemainingSecondsShown`, not frames;
  a `ModifierRow` with its frame count nulled), and constants (a registry, the asking element, a `FontService`) go in as
  state. One field per thing shown, never one on `Element`: an element shows several things of different types, many
  callers are window contents, and a pooled element's content-keyed field needs no clearing. A string already held is
  fine in a key (equality checks the reference first); building a string to key on is not. Keying on a pooled element
  itself is not either -- its content changes under the same reference. This replaced the hand-written ones
  (`TruncatedTextCache`, `ResourceBarValueText`'s own cache, Admin Mode's title fields).
- **Which hover timers tick.** A popup over a menu window (Inventory, Ability Scores, Health, loot, shop, trade) needs no
  countdown: menu mode pauses the simulation, so a duration read once is still right (Ability Scores shows the one its
  row was built with). The hotbar is menu-mode exempt and hovered while the game runs, so a timer in its summary must
  tick: `HotbarController.UpdateSummary` rebuilds only when its gate changes (slot, bound, blocker), so a timer added to
  the summary adds its shown seconds to that gate. None is shown there today -- cooldowns draw on the slot itself.
- **Hover is polled, not sent as events** (decided 2026-12-26). `UiInputController` sets `Element.IsPointerOver`, and each
  reader looks at it in its own update or draw; there is no pointer enter/leave event. Of the 14 classes that read it, 6
  draw a highlight (they draw every frame anyway), 5 look for their hovered child and time it, and 3 need the cursor or a
  timer every frame, so events would remove only the look: about 1 us for 200 cells. They would also add a second path
  that must agree with the flag and must raise a leave before the pool clears an element's subscriptions. Reconsider only
  for something done once as a hover starts (a sound), or for mods that react to hover.
- **Hover delays are counted by `HoverTimer<TTarget>`** (UIEngine): the same target counts up, another starts over, none is
  0. Whoever holds one calls `Reset` when it stops updating: a pooled window that didn't showed its popup with no delay
  when reopened under a still pointer. A view that rebuilds its rows reads its hover before the rebuild (`HealthWindow.Update`),
  since new rows aren't under the pointer until the next hit test; the target is then named by place, not by element.

### The sprite effect: shaders, SpriteEffectBatch, the gradient glow and outlined map text

Landed 2026-10-22 (`PLAN-shaders-and-sprites-tab.md`, child 7 of `EPIC-sprites-ui-engine-and-dev-tools.md`, Phases 0-4);
the whole UI moved onto it 2026-10-23 (`PLAN-ui-on-the-sprite-effect.md`, 7.2); glows, clipping and the map's targeting
overlay moved into it 2026-10-23/24 (`PLAN-shader-follow-ups.md`, 7.3). Everything draws through one shader of UIEngine's
own, in one pass; nothing in the UI uses `SpriteBatch`, and nothing ends the pass to scroll or clip.

- **Compiling shaders.** FNA (FNA.NET 2.1.2, FNA 25.06, SDL3 GPU) loads D3D9 `fx_2_0` effect binaries, which only the Windows
  SDK's `fxc` compiles (MonoGame's `mgcb` output can't be loaded; its tools were removed). `Cadence/UIEngine/Shaders/*.fx` are
  compiled to `.fxb` and checked in with the source's SHA-256 (`.fxb.sha256`); UIEngine.csproj's `CompileSpriteEffects`
  recompiles a source whose hash changed when `fxc` is found (the SDK's newest through the registry, or `-p:FxcPath=`) and
  fails the build when it isn't. Hashes, not timestamps, because a checkout resets timestamps; `.gitattributes` keeps the
  three file kinds byte-exact (`core.autocrlf` would otherwise change the source's bytes). Every pass is `vs_3_0`/`ps_3_0`.
- **Backends.** Phase 0 checked everything on SDL3 GPU / Vulkan (the default), D3D11 and OpenGL (`FNA3D_FORCE_DRIVER`).
  SDL3 GPU's Direct3D 12 can't start in this FNA build at all ("Required shader format ... not provided"), shaders or not.
- **Where the shader lives.** The core sprite effect (`SpriteUber.fx`) is embedded in UIEngine.dll: it is half of a contract
  whose other half is the vertex layout, so they are built together and any Cadence game gets it with no content step. Game
  and mod effects load from content (`SpriteEffectService.Load`, `Content/Effects/*.fxb`). A content `SpriteUber.fxb`
  replaces the embedded one only if its `VertexVersion` parameter equals `SpriteEffectVertex.Version`; otherwise
  one `Console.Error` line names the file and both versions.
- **A batcher of our own, not packed colours.** `SpriteBatch`'s vertex is one RGBA8 colour, too small for tint, alpha and the
  per-sprite settings, so the map draws through `SpriteEffectBatch`: deferred quads in call order, flushed per texture run as
  `SpriteBatch` does, each corner a `SpriteEffectVertex` -- `SpriteBatch`'s position, premultiplied colour and texture
  coordinate, plus a `Vector4` style (`SpriteDrawStyle.ToVertexStyle`): mode, glow, ground row, outline layer. No field is
  spare; the next per-sprite setting adds a vertex attribute and a new `Version`. Corners follow FNA's `SpriteBatch` exactly
  (`SpriteEffectQuads`: origin normalised by the source, a flip swaps texture coordinates and never mirrors the origin).
- **The whole UI is one pass through the effect** (7.2, 2026-10-23). Until then windows drew on `SpriteBatch` and the map
  switched to the batch for its own pass, so outlined text outside the map stayed nine `DrawString`s a string. Moving only
  text would have meant switching passes per string (two flushes each) or queueing text to draw later -- out of order, a
  lower window's text over the window above it. Mainstream engines don't separate text at all (Unity's canvas, Unreal's
  Slate, Godot, Dear ImGui: one shader for sprites and text, order from submission, batching that never changes what is on
  top), so the UI's pass became the batch: `UiRenderService.BeginFrame`/`EndFrame` bracket the frame, `Batch` is the only
  batch, and `PushRenderState`/`PopRenderState` ended and began it as they did the `SpriteBatch` until 7.3 (`SpriteBatchRenderer`,
  `SpriteBatchDrawTarget` and `ContrastTextRenderer.DrawCopies` are gone). `SpriteDrawTargetExtensions` gives any
  `ISpriteDrawTarget` `SpriteBatch`'s `Draw`/`DrawString` shapes with an optional style, so the conversion was a type change
  at each call site; the helpers stay generic over the target so tests can record draws. The map sets the batch's `Glow`,
  draws, and clears it, which draws nothing: each quad that reads a glow or a tile overlay is drawn under the one it was
  queued with, and the batch flushes only when a quad reads a different one from those queued (`QueueWhatStyleReads`). Every UI pixel goes through the uber shader on purpose: a plain-draw shader would end a run at every plain/styled
  boundary, and the UI interleaves them (an icon, its outlined text, the next icon); an unlit, unoutlined draw costs one
  texture read and a few compares on flags uniform per quad. If a GPU capture ever shows the UI's shader time mattering,
  the first step is a branch-free plain technique from the same `.fx`, chosen per flush when every quad in it is plain (no
  extra flushes). `UiDrawsThroughTheSpriteEffectArchitectureTests` fails any code line in UIEngine, Presentation or either
  Workshop that names `SpriteBatch`.
- **What 7.2 measured** (windowed Release, seed 1, frames 600-3600, three interleaved pairs against a saved build of the
  commit before, `-SaveBaseline -BaselineName pre-ui-batch` then `-ExePath`): total draw (`Shell.Draw` + `SpriteBatch.End`)
  medians 0.656 to 0.445 ms/frame (-32%; per pair -47%, -6%, -32% on a noisy machine, -6% the pair whose simulation cost
  matched); the static HUD (hotbar, bars, status effects -- where the outlined text is) 0.096 to 0.050 (-48%); the map
  window 0.490 to 0.347, since it no longer ends and restarts the pass around itself. The headless `-Compare` simulated the
  same world at the same cost. The `GameLoop/SpriteBatch.End` row keeps its name and now times `EndFrame`.
- **The render state is its own service** (2026-10-23). The device, both batches, the unit rectangle, the render-state
  stack and the effect pass lived on `ElementPoolService` -- the pass went there because the stack it ends and restores
  did -- until they moved into `UiRenderService`. Every element takes it as a fourth constructor argument (`Element`
  exposes it as `Render` for the `IElementContent` it hosts), as does every factory; it is not handed on through the pool,
  which would hold a dependency it never uses and hide the one every element has. `DropdownController`, `MapRenderer`,
  `UiLayerHost` and the hosts' frame reset, which used the pool only to draw, take it directly.
- **Elements take `ElementServices`** (2026-11-07). The font service, the pool and the render service travel together as
  an element's one first constructor argument (`ElementServices`, one per host on `UiEngineContext`; `Element.Services`
  hands it on), replacing three arguments every element and factory repeated. A registration helper was considered and
  rejected: C# can't partially apply a constructor, so a helper's lambda still named all three. The pool still holds
  neither fonts nor rendering, and a non-element (`DropdownController`, `MapRenderer`) still takes only what it uses.
- **The drawing helpers hold nothing** (2026-10-23). `LabelRenderer` was the one helper built as an instance and handed to
  every element, and only for its cache of each glyph's ink centre -- a fact about a font, not about drawing. The cache is
  the font's `FontStashTextMeasurer`'s (`GetInkCenterAtOrigin`, beside its widths), so `LabelRenderer` is static like
  `SpriteOrGlyphRenderer`, `SpriteRenderer`, `ContrastTextRenderer` and `GlowRenderer`, and centring takes the measurer:
  `LabelRenderer.DrawCentered(target, fontMeasurer, ...)`, `SpriteOrGlyphRenderer.Draw(..., glyphFontMeasurer, ...)`. A
  caller keeps the measurer where it kept the font (`FontService.GetTextMeasurer`, one per font, kept), so every caller
  shares one cache per font where two panes once each built their own.
- **Text through the batcher.** FontStashSharp offers two renderer interfaces; its quad-level `IFontStashRenderer2` measured
  ~30% slower than `SpriteBatch` text, its sprite-level `IFontStashRenderer` the same, so the batch implements the latter.
  Sprites cost ~10 ns more each than on `SpriteBatch` (a 40-byte vertex against 24); unturned, unflipped ones take a direct path.
- **Measuring draw.** Compare total draw (`Draw.GameLoop.Shell.Draw` plus `GameLoop/SpriteBatch.End`), not one window's
  row: on the shared batch an element's quads are flushed by whichever element next ends the batch, so part of their cost
  is counted elsewhere. A same-sitting before/after: save the before build with the benchmark skill's `-SaveBaseline
  -BaselineName <name>` (or `git archive HEAD | tar -x -C Log/b7` and build it -- a short path, since the spritesheets
  break Windows' 260-character limit under the scratchpad), then run it with `-ExePath` interleaved with the current build,
  in Release. The windowed benchmark times the CPU only; the shader's cost needs a GPU frame capture (RenderDoc, PIX).
- **Corpses desaturate** (`SpriteDrawMode.Desaturate`, `MapVisual.DrawStyle`): grey at their luminance, fully, chosen over
  partial or darkened; the looted loot bag badge desaturates the same way.
- **The glow is light, not an overlay.** `MapGlowTexels` builds one texel per tile (premultiplied, transparent where no aura
  reaches or off the map) over the grid plus a 3-tile margin (the walk's overscan of 2, plus 1 for filtering), into a texture
  `MapRenderer` rebuilds when the grid or `AuraView.Version` changes. `SpriteEffectGlow` maps draw space to texels so a
  tile's centre is its texel's centre (an affine `SpriteEffectTileTransform`, the inverse of the camera's
  `TileScreenTransform`, so any projection's grid reads it; the tile overlay uses the same, with its tile's screen size
  beside it for a fill's rise and a ring's depth); the effect reads it with linear filtering (its own `sampler_state`), so light shades
  smoothly, and lights nothing where the read point's own tile is unlit, so the gradient stops in a hard line at an aura's
  last tile, on purpose. Floors and wall faces (the ground image as blitted, the fill, and live face overhangs, so a face
  looks the same cached or live) read it per pixel; anything else standing -- occupants, glyphs --
  no longer reads it at all ("Aura look"). Wall tops, health bars and badges are unlit (the overlay used to tint them).
  The cached terrain image is two: the ground (lit as blitted) and the tops (unlit). Each aura's opacity at full power is
  its own, `AuraDefinition.GlowOpacityMultiplier` (content key `go`, default 0.5; lava 0.75), averaged by power where auras
  overlap.
- **Outlined map text is two draws per glyph, not nine.** One draw per glyph matched the nine at 18-36 px but not at 12 px
  (close glyphs' outlines covered a neighbour's fill) nor faded (eight faded copies compound to a near-opaque body). So
  `SpriteEffectBatch.DrawOutlinedString` keeps the nine's order: the string's outline layer (`OutlineOnly`; quads grown a
  texel and a pixel -- FontStashSharp's atlas leaves a wider gap between glyphs -- painted black at
  `1 - product(1 - alpha * neighbour)`, neighbours found from `ddx`/`ddy` of the texture coordinate), then its fill. It
  matches the nine within 2/255 on all three backends at 12-36 px and faded. 300 outlined labels: 0.063 ms against 0.277.
  Since 7.2 every outlined string in the UI is drawn this way (`ContrastTextRenderer.Draw` hands it to the target's
  `DrawOutlinedString`); the nine copies are gone.
- **Pixel-exact is not a goal** (7.3, the user's rule): when drawing moves into the shader, a faster or smoother look wins
  over matching the old quads, as long as it tells the player the same thing.
- **A glow is one quad** (7.3 Phase 1). `GlowRenderer`'s `InteriorFade`/`ExteriorFade` were five 1 px rectangular rings of
  four edge rectangles each (20 quads; 40 for the double glows on attention and compare-eligible cells). They are now one
  quad of the unit rectangle in `SpriteDrawMode.FadeInward`/`FadeOutward`, the depth (`FadeRingCount`, 5) in the vertex's
  spare style byte: the shader finds each pixel's distance to the edge from the texture coordinate over its `ddx`/`ddy` and
  fades linearly from `FadeMaximumAlpha` to nothing -- the rings' alphas at every pixel centre at 1:1. Inward leaves the
  first pixel clear (a window's 1 px border sits there), as the rings did. Corners were tried rounded and kept: the
  distance to the clear area (inward) or the rectangle (outward) is Euclidean.
- **Clipping is per quad, not a pass** (7.3 Phase 2). Every scrollable element used to end and restart the batch up to
  four times (a viewport and transform around its content, a scissor around its children). Now each quad carries a clip
  rectangle (`SpriteEffectClipRectangle`, four shorts; vertex 36 bytes) and the shader discards outside it, and the batch
  holds a `DrawOffset` added to positions as they are queued -- `CameraTransform` was only ever a translation. So
  `UiRenderService.RenderState` is `(DrawOffset, ClipRectangle?)`, push and pop set them on the batch without ending it,
  and the device's viewport and scissor are the screen's all frame. A quad wholly outside its clip is never queued. A glow
  or tile overlay set while the offset changes moves with it, and what was queued before keeps the placement it was queued with.
  **MojoShader refuses `texkill` straight from an input register** (`clip(input.ClipDistances)` compiled under `fxc` and
  crashed the game at load); the shader discards on a computed minimum. No test loads the effect, so a shader change is
  only proven by running the game -- the windowed benchmark caught this one.
- **The map's targeting overlay is one quad** (7.3 Phase 3). `MapGameOverlay` drew a wash per tile, a backdrop and a fill
  per telegraphed tile, and the selection ring's 20 quads per selected tile. It now writes each tile's layers into
  `MapOverlayTexels` -- five texels a tile (`SpriteEffectTileOverlay`): a wash (every flat wash and charge backdrop
  composited in order), two fills (the two nearest to resolving, larger first), a ring, and the fractions -- uploads them
  and draws one quad in `SpriteDrawMode.TileOverlay`, whose pixels read their tile's texels point-sampled and lay them
  over each other; a fill's top edge is anti-aliased over a pixel and the ring is `FadeInward`'s. **Uploading one texture
  every frame stalled the CPU** (map draw +73% in a matched pair): the GPU may still be reading it from the frame before.
  Rotating through three (`TexturesInFlight`) removed it -- the rule for any texture written every frame.
- **What 7.3 measured** (windowed Release, three interleaved pairs per phase against a saved build of the phase before):
  every phase level in the default view, which has few glows, scrollable windows or telegraphs; the headless `-Compare`
  simulated the same world each time. The gains are in the cases the default view doesn't show (an inventory full of
  compare glows, a long scrolled tab, a crowd of telegraphs), checked by eye.
- **No tilemap shader** (7.3 Phase 4). Rebuilding the cached terrain image on a camera step (a probe scrolling one tile
  every 10 frames, then reverted): 0.6-0.9 ms at the default zoom (worst 2.5), 1.7-2.2 ms at Neighborhood (worst 5),
  5.6-6.7 ms at Borough (worst 14). A per-tile lookup shader can't take sprites reaching two tiles past their own, faces and
  tops, and live overhangs without becoming a second renderer; scrolling the cached image and redrawing only the exposed
  strip would be the fix if one were needed. None is: the zoom levels are gone (a sliding scale with no use in the game,
  PLAN-map-projection.md), and at the game's 36 px a camera panned at running speed costs 0.100 ms/frame of rebuilds
  averaged ("Map projection").

### The Sprites tab

Landed read-only 2026-10-22 (`PLAN-shaders-and-sprites-tab.md`, Phase 5); an editing tab since 2026-12-11
(`PLAN-workshop-edit-sprites.md`, Phase 1, "Sprites as an editing tab" below). The drawing pieces stay in
`Cadence/Workshop/Sprites`, engine-side, on SpriteFormat and UIEngine only; the tab is `Builders/Sprites`.

- **Layout.** Entries in a `ListView` (name, kind, cells; the worst problem's glyph), the sheet (`SpriteSheetView`: the
  selected entry's grid and cells marked, a wall's face gold and top cyan; the wheel zooms 1x-16x about the centre, a
  right-drag pans; a choice of sheet when an entry draws from several), and details (`SpriteEntrySummary`, the placement
  preview with a 1x1-3x3 footprint, the link preview). Both previews draw through the sprite effect, so a tint, turn or
  placement looks exactly as on the map.
- **Problems.** `SpriteEntryView.Problems`: what the game refuses at load (`SpriteManifestValidation`) is an Error, a cell
  that doesn't fit its part's span or a missing sheet a Warning. As an editing tab these are the record's own problems
  (`SpriteRecordProblems`), at its fields, in the Error List as every table's are.
- **Shared with the WinForms tool, not copied.** `SpriteLinkLayout` (was the tool's `LinkLayout`) and `SpriteEntryRules`
  (spans and misfits) moved into SpriteFormat. The WinForms tool itself was deleted in `PLAN-workshop-edit-sprites.md`
  Phase 1b (2026-12-12), before the sheet's editing gestures moved to the tab (Phase 2).
- **Editing on the sheet (Phase 2).** Every gesture is a pure function in `SpritePartEdits` (engine-side, beside
  `SlotFiller`, which moved from the tool). Each takes the sprite and returns the sprite it makes, a description and
  the cell to select, or a refusal with its reason (`SpriteEditResult`). `SpritesTab.ApplyEdit` decodes the record as
  it stands, runs the edit, writes the result through the codec with the disabled envelope kept, and restores the
  record to that line as one undo step. A refusal goes to the status line and changes nothing.
  - **The sheet.** The whole image is a pointer drag. `Element.OnPointerDragStartedAction` gives the press position,
    and a pointer drag never also clicks. A press-and-release on a marked cell selects that cell. Anywhere else, with
    Shift held or after a drag, it places `SpritePartEdits.CellBetween` (a click: the toolbar's span from the cell,
    refused off the sheet; a drag: exactly the cells covered) into the selected part:
    - an options part gains an option, and the same picture twice is refused;
    - a linked part fills its selected slot, in the set's tint.

    An empty slot is selectable for this (`SpriteCellSelection.IsSlotIn`).
  - **Kind.** A property row above Linking, though no field holds it: the source offers it through `IContentInspectorSource.ChoiceFor` (`ContentInspectorChoice`: its label, choices, the one read from the object, and what choosing does), and the inspector builds it as a field row. Changing it reshapes the cells: options become one Cardinal set each, with the option in its default
    slot; a linked part's distinct pieces become options; a Cardinal set becomes a wall's top.
  - **The picker's own controls.** Each filled tile has a close button (X) at its top right: an option is removed, a slot emptied. The picked cell's heading has no Move or Delete (`ContentInspector.BuildElement`'s `offersMoveAndDelete`, false for a picked element), and nothing reorders cells until drag and drop does (TODO). There are no turn or mirror buttons: they only set the cell's own Turn and Flip fields.
- **Picking a sprite (Phase 3).** A reference row may carry several actions (`FieldEditorDescription.Actions`, a
  `FieldRowAction` each, `FieldRow.ActionRequested` with its index), so a sprite field on an item, action or terrain
  shows New... and then Select... (`IContentInspectorSource.SelectRecordOffer`, offered by `GameInspectorSource` for
  references to the Sprites table alone).
  - Select... raises `ContentInspector.SelectReferenceRequested`. The editing tab records the pick on
    `ContentEditing.PendingPick` (`ContentReferencePick`) and opens the referenced table's tab: on the record named, or
    as it was left (`TabNavigator.RequestOpenTab`).
  - While a pick waits for a table's record, that tab's command bar leads with Select and Cancel, on a row of their own
    (`RecordCommand.EndsRow`), so the mode shows. The rest of the tab
    works as always, so a sprite can be made or changed first. This is generic: any `ContentEditingTab` shows them.
  - Select is `ContentWorkspace.SelectReferenced`: one step whose origin is the record that asked, so one Ctrl+Z takes
    the reference back and leaves the sprite. It is refused, with its reason, on a deleted or disabled record
    (`SelectRefusal`), or when the record that asked is gone. Select then returns to that record with the field
    focused.
  - Cancel returns with nothing changed. Starting another pick replaces a waiting one.
  - **Sheet offsets.** A sheet's grid may start in from its top-left (`SpriteSheetRecord.OffsetX`/`OffsetY`, "ox"/"oy"),
    for art drawn off the sheet's own grid. Every column-to-pixel conversion goes through the record (`LeftOf`, `TopOf`,
    `ColumnsAcross`, `RowsDown`). "Player - Idle" is 16x16 cells from 8 pixels in.
  - **Integer choices.** An Integer field may list the only values an editor offers (`ContentField.IntegerChoices`): a
    dropdown written as the number. A cell's Turn is 0, 90, 180 or 270.
  - **The sheet pane is pooled.** The element pool hands the same `SpriteSheetWindow` out again when the tab reopens, for example after a publish replaces the session. Its rows were closed with it, so its `Build` override forgets every control it built; otherwise it kept references to closed rows and showed an empty pane.
  - **Quarter turns.** A quarter turn is refused for a cell that isn't square on its sheet. Copy to... offers only the
    turns the layout and the piece allow.

### Sprites as an editing tab (2026-12-11)

`PLAN-workshop-edit-sprites.md`, Phase 1. `Builders/Sprites/SpritesTab` is a `ContentEditingTab` over the Sprites table,
built first in `BuilderTabs.Create`, after the other tabs in the strip.

- **Codecs from the host.** No module declares the Sprites codecs, so the workspace reads through
  `ContentWorkspace.Types`: the session's registry `WithOwners(new SpriteContentTypes())`, a copy that leaves the
  session's alone, made again with each rebuilt session.
- **No trial build checks a sprite, so the record does.** The game build reads only the table's index, so the rules
  the game loads sprites by (`SpriteManifestValidation`) are the record's checks (`SpriteRecordProblems.ChecksOf`): an
  error keeps it out of master as a trial failure keeps an item, with the game's own sentence in the Error List. A sprite
  with no cells (a new one) is kept in Drafts the same way. The plan's `PublishCheck` wasn't needed.
- **Across records.** `ContentEditingTable`'s `crossRecordProblemsOf` is given every record as it last decoded on each
  refresh: two sprites with one name are each an error at `n`, a cell outside its span or a sheet that isn't there a
  warning at the cells (the "Has warnings" filter).
- **No Cascade.** `IContentEditingTable.OffersCascade` (false for sprites): Disable asks between a replacement and
  "Confirm With No Replacement", and `ContentWorkspace.DisableWithCascade` refuses.
- **Used By.** Content's `sp` references come from the tables' schema walk as any reference does; code's from
  `ContentReferenceIndex` (`ContentRecordKind.Sprite`, `DrawsSpriteInCode`): "Blueprints (code)", "Loot boxes (code)" and
  "Interface (code)" over the constants' `UsedBy` lists. Those refuse Delete of a published sprite.
- **The Workshop draws what is held.** `HeldSprites`, run by `ContentEditing.RunEachUpdate`, builds a manifest from the
  table's records whenever its `ProblemsVersion` moves (a disabled record a redirect to its replacement; a record
  breaking a rule left out, as the game leaves it out) and swaps it in with `SpriteSheetService.ReplaceSprites`. What
  resolves a sprite as it is built (rows, icons, Terrain Details) shows it the next time it is built; the Map tab's
  `AreaMapView` makes its `MapRenderer` again when `SpritesVersion` moves, since a renderer keeps what it resolved.
- **Layout.** Browser, inspector, Sprite Details (`SpriteDetailsWindow` over `SpriteDetailsContent`, an
  `IDetailsContent`: name row, placement preview with the footprint choice, link preview, the comparison lines -- kind,
  cells, pixels per tile, pivot, reach -- and `SpriteEntrySummary`), then the sheet as the details pane
  (`SpriteSheetWindow`, marks only), right of the preview as the Map tab's details are.

### Sheets, and a selected cell (2026-12-12)

`PLAN-workshop-edit-sprites.md`, Phase 1b (Decisions 13-15).

- **A sheet is a record.** `Sheets.jsonl` (`SpriteSheetRecord`: path, cell width and height, 16 by default; `SpriteSheets`,
  SpriteFormat) holds every sheet a sprite draws from, by a Guid derived from its path (`SpriteSheetRecord.IdFor`). A
  cell names its sheet by that Guid (`sh`, a `Reference` to the Sheets table) and holds no size: every geometry question
  takes the sheet (`SourceRectangleOn`, `PlacementFor(cell, sheet)`, `HeightRows(sheets)`, `CanQuarterTurnOn`), so the
  in-memory cell can't disagree with its sheet. A cell on a sheet no record holds leaves its sprite out, as any rule
  the game loads sprites by does. The Sprites header went to version 2; master and Drafts were converted once, each
  cell's drawn rectangle checked equal before and after.
- **Sprites follow their sheet.** The sheet is a reference, so a sheet's edit re-evaluates every sprite naming it
  (`ReevaluateRecordsNaming`); `HeldSheets` rebuilds the held `SpriteSheets` on the table's `ProblemsVersion`, and
  `HeldSprites` rebuilds the manifest when either table's version moves -- one cell-size change redraws every sprite on
  the sheet, and Undo puts them back in one step.
- **The Sheets tab** (`SheetsTab`, its table built before the Sprites table, which checks against it): the browser by
  folder and no preview column (`RecordBrowserTab.HasPreview`); the sheet is drawn in the inspector under its fields
  (`SheetInspectorSource`, a `ContentInspectorDecoration` with `AfterFields`), cut by the grid the fields hold now. New
  opens the system's file picker at `Content/Spritesheets` for PNGs, several at once (`FileOpenDialog`, engine-side in
  `Cadence/Workshop/Files` over `SDL_ShowOpenFileDialog`: SDL answers on a thread of its own, so the choice is queued
  and the tab takes it on its next update). Each file under the folder no record holds becomes a sheet, all in one
  undo step (`SheetsTab.PlanNewSheets`, `ContentEditingTable.CreateNew(jsons, ...)`,
  `ContentWorkspace.RecordCreations`); one outside the folder or already a sheet is named on the status line. Delete is
  refused while a sprite draws from the sheet (`ContentWorkspace.DeleteRefusal`, naming what does) and Disable always
  (a sheet is deleted once unused, never replaced). Two records with one path are an error, a missing file a warning.
- **One selected cell per sprite.** `SpriteCellSelection` (part, cell index) is kept per record by the Sprites tab and
  set four ways: a tile in the inspector's cell picker, a click on the sheet (`SpriteSheetView.CellClicked`), the
  arrows in Sprite Details (`Step`, wrapping across parts) or a click on a piece of its placement or link preview (their
  `CellClicked`, from the rectangles each draw recorded), and going to a field inside a cell (`FocusField` tells the
  source first, `IContentInspectorSource.FocusingField`, so a problem or a change picks its cell). The sheet marks it,
  the placement preview draws it, the link preview shows its variant set with the selected slot outlined, and the
  inspector builds its fields under the picker. Sprite Details is only the name, the cell arrows (one width) and the
  previews: what it said about a cell or a sprite is the inspector's.
- **The cell picker.** `IContentInspectorSource.PickerFor` names, for an object's schema, a `ContentInspectorPicker`:
  a block drawn by the source (placed at the top or before a field), the element it picks (built under it, at its own
  path, by the inspector's own element rows) and an `AddTo` that appends an element the source gives. `IsShownByPicker`
  leaves out the list rows it stands for. The Sprites tab's (`SpriteInspectorSource`, over the game's source through
  `DelegatingContentInspectorSource`) draws every part's cells as tiles under one heading per part
  (`SpriteCellPicker`, `SpriteCellTile`: the cell contain-fitted, selected outlined, a problem in its colour, an empty
  slot faint and disabled; a linked part's variant sets each start a row), so a wall top's cells read as its face's.
  "+" adds a cell on its neighbour's sheet one span along, so it decodes, and picks it. A part's Linking comes before
  its cells. A linked part's variant set chances are percent fields on the sets' headings: changing one shares the rest
  among the others in their proportions, so they always add up to 100 (`SpriteInspectorSource.Rebalanced`), and New
  variant set copies the last set, padding it with empty slots first, with an equal share; Delete, beside each set while
  there are several, removes a set and its slots, sharing its chance among the rest in proportion (`WithoutSet`) -- each one step, through the
  picker fill's `Change`. A cell's Width and Height (its span in grid cells) default to 1, written as absent;
  a part's Expected width and height are optional (none: what most of its cells have) and override nothing, a cell
  differing being a warning. An unset field's tooltip ends "[b]Unset:[/b] default", after an empty line when a hint is
  above it (`FieldRow`), and a hint's "none:" sentence goes on its own line the same way (`ContentFieldLabels.HintText`).
  A picker's fill holds its own copy of the JSON, so a click long after it was drawn still reads it.
- **The command bar wraps.** A browser's commands flow onto as many rows as the inspector's width needs, the view
  options right-aligned on the last row or one of their own; the details preview no longer has a Compare title button.
- **Long names.** Headings in the browser are one line, cut with "...", the full heading as their tooltip; the
  Sprites sheet pane names its sheet by file name, the full paths in the choice's tooltip.
- **Sheets from the source tree.** The Workshop draws and registers sheets from the source tree's `Content/Spritesheets`
  (`RepositoryPaths.SpritesheetsDirectory`, handed to the host as an absolute folder, which every `Path.Combine` under
  it keeps), as it reads master from there: a PNG put there is drawable at once, and the file picker, Copy Location
  and Open Location all name the file the repository holds, never the build's copy. The game still reads its output's.
- **Sheet names.** A sheet may be named (`n`, `SpriteSheetRecord.Name`; empty is the file name, `DisplayName`): the
  browser, the Sheet reference choices, the Sprites sheet pane and its title show it, and the search matches the name
  and the file name. A sheet row's menu adds Copy Location and Open Location (`MenuOnlyCommandsFor`: commands offered
  only on the menu, never as buttons).
- **A picker per part.** Each part's cells are a picker under its own Linking -- a face's at the root, a wall top's
  under Top -- and the picked cell's fields are built under the picker holding it. A linked part's variant sets are
  laid out by where each slot is used (`SpriteLinkLayout.DisplayLayout`: a top as the pieces of a room, a run and a
  pillar; a face as left end, middle, right end, standalone), the next slot to fill is "+" in its place, and a "+"
  after a full set starts the next. A line under the heading says how a tile chooses: one at random for options, the
  slot its neighbours call for when linked, a set at random first when there are several (with each set's chance).
  Linking's and Top's hints (their tooltips) say what each kind of linking means.
- **Rows follow the inspector's width.** The inspector rebuilds when its row width changes since it built, the width
  measured as if the scrollbar were shown (`Element.ScrollbarGutterSize` added back), so the bar showing or hiding
  never rebuilds it. A record shown before its window was laid out was otherwise built at the window's first size.
- **Rows clear of the scrollbar.** A browser builds its rows at the list's width before it knows whether the
  scrollbar shows; each update it gives every row the list's content width once they differ
  (`RecordBrowserTab.FitRowsToList`), so the markers move in from under the bar in every tab.
- **A formatted hint.** `IContentInspectorSource.HintFor` gives a field's label tooltip as formatted text, in place of
  the plain hint its display name ends with: Linking's is a bold-led paragraph per kind (`SpriteInspectorSource.LinkingHint`),
  while the codec keeps a one-line plain hint for anything else that reads the schema.
- **The status line fades.** A message holds for 5 seconds, fades over 1 and clears (`WorkshopStatusLine`),
  is one line cut with "...", and carries the whole message as its tooltip. A running build's "Building..." never fades:
  another message shows over it for its 5 seconds, then it returns, and it goes when the build ends.

### Loading content by id (2026-12-26)

`PLAN-content-plumbing-to-engine.md`. A game indexes its tables and decodes a record the first time it is asked for. What
does that is Engine's, over any record type; what the tables are is Game's.

- **The pieces.** `IndexedContentTable<T, TSummary>` (`Engine.Content`) is one table: its index, what is decoded so far,
  and the fall back to the record beneath when a save's fails. `CatalogTableLoader<T, TSummary>` checks a record and
  registers it, what it holds first (its auras, a scroll's spell). `LoadingCatalog<T, TSummary>` (`Engine.Modules`) is a
  catalog that asks its sources, in the order added, for a Guid it doesn't hold: `ActionCatalog` and `ItemCatalog` are
  ones, and `ItemCatalog` asks `LootboxCatalog` before the content. A save's tables are `ContentStoreTable<T>`
  (`Engine.Persistence`).
- **Game keeps** the table and file names, `DefinitionSummary`, the tables read whole and the sprite reference check
  (`GameContent`), and the order of it all (`ContentCatalogLoader`: a save's auras, then actions, then items).
- **One load lock for all the tables of a read** (`ContentReadState`), and it must stay one: decoding nests (an item
  decodes its scroll's spell, which decodes its auras), so with a lock per table two workers could each hold what the
  other waits for. `IndexedContentTableTests.RecordsOfTwoTablesNamingEachOthers_LoadFromTwoThreadsWithoutDeadlock` holds
  it.
- **Auras load the same way and register their own.** `AuraCatalog`'s byte ids, its 256 limit and "the first registration
  wins" are rules of the aura field, not of loading, so it isn't a `LoadingCatalog`.
- **Measured** (Release, headless, seed 1): no difference in frame cost or startup, and no missed loads.
- **Actions, items, auras and effects themselves stay in Game**, looked into when this moved:
  - `Effect`, `IEffectEntry` and `EffectContext` name body parts, stat modifiers, immunities, auras and scrolls, and
    24 of `EffectServices`' 28 members are Game types. What is generic is a few hundred lines of lists and loops.
  - The definitions and `IActionActivator` hold effects, and the definitions use XNA's `Color`, which Engine doesn't
    reference (TODO.md "Remove XNA from Game and Presentation, starting with a colour wrapper").
  - The aura field's storage waits for a second user (TODO.md "Generalize the aura field's pieces when Explosions and
    Traps land").
  - A shared abilities project in `Cadence` is worth designing only once a second game exists to shape it.

### Workshop content editing (2026-11-14)

`PLAN-workshop-edit-items.md`, Phases 0-3. The Items tab edits, saves and disables; everything under it is built for
any table with a codec. Its users are the Items, Actions, Auras, Terrain, Sheets and Sprites tabs; Sheets and Sprites are the first tables
outside the game build.

- **Where it lives.** Engine (`Engine.Content`): `ContentField.Default`, `ContentTableLines` (a table file by Guid,
  every other line kept byte for byte, new lines at their Guid's place). UIEngine (`UIEngine.UI.Fields`): a row control
  per value kind behind `FieldEditorDescription`, which names no content type. `Cadence/Workshop/Editing`: the record as
  JSON (`EditableContentRecord`), schema validation, the generated `ContentInspector`, the undo log, the reference walk,
  `ContentTableFiles`, `ContentEditingTable<T>` (one table's documents), `ContentSaver` (routing and writing a save) and
  `ContentReplacements` (following a disabled record to what replaces it). The game's Workshop (`Builders/Editing`):
  `ContentWorkspace` (the model: the session, the log, the tables, what may be done to a record and doing it, the
  rebuild), `ContentEditing` (the side the tabs and the shell talk to: status text, the open tab's typed text, undo
  navigation, the session swap), `ContentEditingTab<T, TPreview>` (the tab) and `SessionContentTables` (each table a
  record can name, read from the session -- the one place a table name meets its catalog).
- **The table and the saver know no game** (2026-12-26, `PLAN-content-plumbing-to-engine.md`). A table asks its workspace
  only for what `IContentEditingWorkspace` holds, and the saver gets a `ContentSaveSource` (where the files are, master
  as read, the trial build); `ContentSaving` adds the game's session rebuild and the paths of what is kept beside the
  content. `ContentEditingTableTests` runs both over a made-up record type with no session. The interface has one
  implementation, so it holds only what the table calls: add to it when a table needs more, never in advance. The
  workspace, `ContentEditing` and the tabs stay in the game's Workshop, since they read a `GameSession` and show
  Presentation's windows.
- **Rules live in the workspace, never the tab.** Delete (a published record only while nothing names it), Disable (a
  published record) and Enable each have a refusal (`ContentWorkspace.DeleteRefusal`/`DisableRefusal`/`EnableRefusal`)
  that the command's Enabled and tooltip read and the operation checks again, so every caller gets the same answer.
  The workspace returns what happened (a refusal, a `ContentSaveReport`, a `ContentEditStep`); `ContentEditing` turns it
  into the status line. Records are keyed by table and Guid (`ContentRecordKey`) wherever more than one table can meet.
- **Change tracking is the record's.** Every change goes through `EditableContentRecord`'s methods, which advance its
  `Version`; its JSON, `IsChanged` and each document's reference walk (`ContentRecordDocument.ReferencesNamed`) are worked
  out once per change, so the shell's per-frame unsaved check costs nothing. `Root` is for reading: a write to it is
  missed. Looks are compared through an index by glyph and colour and by sprite, not pair by pair.
- **The record is its JSON, never the definition.** Unknown keys and wrong-kind values are kept and shown read-only;
  the definition is decoded from the JSON after every edit, for the preview and the checks. Master is written only by
  the codec, from what that decode gives (`ContentTable.WriteLine`/`WriteDisabled`), so a published line is canonical;
  a draft line is the JSON as edited, decoding or not.
- **Saving.** Ctrl+S writes every changed record to `Definitions/Drafts` and never touches master. Publish (Ctrl+Shift+S,
  or a record's Publish) routes each record: an error at any layer, or naming a record that is only a draft, keeps it
  in Drafts; the rest are trial-built over master alone in memory, and each the build fails goes to Drafts with the
  failure. There is no "held" state: once Ctrl+S stopped publishing, the only thing it did was keep a draft out of
  Publish. A deleted published record is saved as a removal line in Drafts (`{"id":…,"rm":true}`,
  `ContentTableFiles.RemovalLine`) and leaves master on the next publish; a draft identical to master's record is
  removed rather than written. A publish reads master once (`ContentSaveSource.ReadMasterFiles`): its trial builds and its
  writes start from that one reading, so what was tried is what is written. It runs on the main thread, about 0.1 s a
  trial round warm: moving it to a worker would need edits frozen until it lands, since `CompleteSave` marks the records
  as saved.
- **Not filled in yet.** A required value an edit or undo newly leaves missing isn't shown as a problem until the
  record is saved or the value is filled in; it still stops the record publishing.
- **Disabling is ordinary editing.** `off` and `rep` are written into the record's JSON (the inspector shows them as
  its Disabled section, not as fields), so Disable, Enable and choosing a replacement are undo steps like any other, and
  Cascade is one step over several records (`ContentWorkspace.ApplyStep`). Cross-record problems -- a replacement that
  isn't published or comes back round, an enabled record naming one disabled with nothing replacing it -- are worked
  out after every change (`RefreshCrossRecordProblems`). What only code names (blueprints' `UsesItems`/`UsesActions`,
  the terrain world generation and Admin Mode lay) refuses Delete and Cascade; Replacement still works.
- **The session.** The Workshop's own session is rebuilt on a worker after each save, its mods validated again against
  master as saved (`WorkshopContentBuilds`, App; previews use the mods the latest build validated), and swapped between
  frames in one order (`ContentEditing.Update`): window factories bound to the old session are replaced first
  (`ElementPoolService.ReplaceFactory`), then the workspace's session, whose `SessionReplaced` reopens the tabs, keeping
  their selection by Guid. Documents, edits and the log outlive it. Undo and Redo are the shell's (`IWorkshopEditing`),
  given its `TabNavigator`, and focus the control of the field the step changed (`ContentEditStep.OriginFieldPath`, from
  `ContentInspectorEdit.FieldPath`; `off`/`rep` for Disable, Enable and Cascade) in the open tab or the tab they open --
  the nearest row above it when the field is gone; New and Delete name none.
- **Records that decode through another** (2026-11-26, with the Actions tab): a scroll holds its decoded spell, so an
  edit, undo, add or removal of any held record re-evaluates every held record of any table that names it, one step
  out (`ContentWorkspace.ReevaluateRecordsNaming` over `IContentEditingTable.ReevaluateRecordsNaming`), and its tab
  shows it at once -- before anything is saved. The Map tab's previews follow the same rule (2026-12-09): each is built with every held record that differs from master on top, as a Drafts layer (`ContentWorkspace.HeldEditsFiles`, `GameBootstrapper.Build(..., drafts:)`), and is built again when those change (`AreaPreviewCache.FollowHeldEdits`). The decode resolves through the workspace (`TryResolve`): a held
  record as it last decoded, a disabled one's replacement as the game resolves it, else the session's content. A table
  a record decodes through is built first in `BuilderTabs.Create` (Actions before Items).
- **The Workshop shows plain values.** A details window there has no user (`NoWorkshopPlayer`): each definition's own
  numbers, with no ability-score bonus, Intelligence scaling or modifiers. Values for chosen entities are TODO.md's
  "Workshop Test Preview".
- **Adding an editing tab** (checked with Auras, 2026-11-14, and not kept; the Actions tab is the second built,
  2026-11-26):
  1. A `ContentEditingTable<T>` in `BuilderTabs.Create` over the session's definitions: name, mod origin, the per-record
     checks (`ContentChecks.ProblemsOf`), and optionally its look (for the same-look warning) and a stand-in for a
     record that doesn't decode (`ActivatablePlaceholder` for actions and items; an action's holds an activator, which
     it requires), a limit (`capacity`, the auras' 256), problems its tree alone can show (`treeProblemsOf`), and how it
     makes a new record (`ContentNewRecords`: the noun and starting fields, the tab's static `NewRecords`, which
     "New..." reads too). Build it before any table whose records decode through it.
  2. A tab deriving `ContentEditingTab<T, TPreview>`: title, the name key,
     browser sections, the row's look and the preview. About forty lines. Its Uses and Used By (the bottom panel) come
     from the workspace: the documents' reference walk joined with the index.
  3. Its preview window's factory in `BuilderTabs.RegisterElementFactories` if it reads the session (so it is
     replaced on a rebuild).
  4. Anything only the game knows about its records (sprite pickers, notes, decorations) goes in `GameInspectorSource`,
     naming fields by the codec's own key constants (`ActivatableContent.*Key`), never a literal.
  5. A table records can name that isn't in `SessionContentTables` yet gets its entry there.
- **The Auras tab is the third user** (2026-12-08, `PLAN-workshop-edit-auras.md`), and the first whose preview isn't an
  activatable's: `IDetailsContent` asks a content only for its comparison stats (`ComparisonStats(mode)`), so
  `AuraDetailsContent` (Strength, then Each tick, Description, Tags) compares in Compare Previews as an item does,
  magnitude and falloff marked changed only. Its table is built first: actions and items decode their grants through
  it. Its title counts toward the game's limit ("Auras 12/256"; `IContentEditingTable.Capacity`), and New, Duplicate
  and Enable are refused at it (`ContentWorkspace.NewRefusal`), as is restoring a deleted record that isn't disabled
  (`ContentWorkspace.RestoreRefusal`: a disabled one doesn't count toward the limit).
- **The Terrain tab is the fourth user** (2026-12-09, `PLAN-terrain-as-content.md`). Its table is built after Auras,
  because a terrain decodes its `AuraSourceGrant`s through the Auras table, so an aura edit shows on the terrain at once.
  Its sections are Floors and Structures, and its filter is what the effects hold (contacts, auras, both, neither).
  - **Terrain Details** (`TerrainDetailsContent`, Presentation) shows, in order:
    - a 3x3 sample drawn as the map draws it (`TerrainSampleElement`: a structure joined, with tops raised over its
      faces);
    - the contacts, under "On stepping on" and its repeat;
    - each aura grant, with its aura's section;
    - the description and the contact tags.
  - A terrain may name only an entry a cell can apply. An entry of any other type is an error the moment it is chosen
    (`TerrainTab.EntryTypeProblemsOf`, over `TerrainContentValidation.AllowsEntryType`).
  - The sprite picker and the appearance preview are the ones items use (`GameInspectorSource.AppearanceTypeNames`).
  - A terrain held in the Workshop and not yet published may be named by an action
    (`ContentChecks.ResolvingTerrainThrough`, `ContentWorkspace.TryResolve`).
- **"New..." on a reference** (2026-12-08): a `Reference` row to a held table that makes records
  (`IContentInspectorSource.NewRecordOffer`; the game's: every held table with `ContentNewRecords`) carries a "New..."
  button between its picker and its revert (`FieldEditorDescription.ActionLabel`, `FieldRow.ActionRequested`), disabled
  with the refusal as its tooltip at the table's limit -- asked again, without rebuilding the rows, whenever the
  source's `NewRecordOffersVersion` moves (the game's: `ContentWorkspace.TablesVersion`, the held tables'
  `ProblemsVersion`s, which move with every record added, evaluated or taken away). The offer is asked per field
  (`NewRecordOffer(schema, field)`), so a field may choose the new record's starting fields
  (`ContentInspectorNewOffer.FieldsOf`): a scroll's Spell row makes a spell (`ActionsTab.NewSpellFields`), where the
  Actions table's own fields would make a Direct action the scroll can't cast. Pressed, the inspector asks its owner
  (`ContentInspector.NewReferenceRequested`) and the workspace makes the record and points the reference at it as one
  step (`ContentWorkspace.CreateReferenced`): undone, both are gone -- undo puts a step's records back last first, so a
  record made in it outlasts what named it. A new record that doesn't decode is refused before anything changes or is
  logged. Then its own tab opens with it selected and its name field focused
  (`TabNavigator.RequestOpenRecord`, `ContentNewRecords.NameKey`). It is
  what inline aura definitions would have bought (below), for any reference: a scroll's Spell row has it too.

### Auras as edited content (2026-12-08)

`PLAN-workshop-edit-auras.md`.
- **The Workshop checks a named aura against the held one.** `AuraContentRegistration.ProblemsOf` takes a lookup, not
  the catalog: the game passes its catalog, the Workshop `ContentWorkspace.TryResolve` (`ContentWorkspace.Checks`,
  `ContentChecks.ResolvingAurasThrough`), so an edit never reads as two definitions under one Guid. That rule still
  fires where it exists to: a definition made in code.
- **The aura catalog follows replacements**, as `Catalog<T>.Get` does: `AuraCatalog` resolves a Guid through the
  content's aura redirects before matching, so terrain and blueprints, which hold Guids in code, radiate a disabled
  aura's replacement. Delete and Cascade stay refused for what they name ("code"); Confirm With Replacement works.
  Since `PLAN-terrain-as-content.md`, terrain is a content dependent of its auras (a Terrain record that "radiates it"),
  and the aura definitions' codec is `AurasModule`'s. Blueprints are what is left as code.
- **An aura's effects hold only entries placed on each target.** An aura tick applies every entry to each entity it
  reaches, so an entry placed once or per tile (`AuraSourceGrant`, `TerrainChange`: `IEffectEntry.Placement`) is
  refused at its field (`AuraContentValidation.ProblemsOf`, in `ContentChecks` and the build), and the Workshop shows
  it the moment the entry is chosen, before the record decodes (`AurasTab.TickPlacementProblemsOf` over the tree,
  `AuraContentValidation.PlacementOfEntryType`).
- **No inline aura definitions.** A Guid derived from an aura's content would make every edit a different aura, merge
  two holders' identical auras into one (the stronger winning), and leave it unable to be disabled, replaced or listed
  on its own -- and spend the 256 per variant. "New..." on a grant's Aura row gives what inline would have.
- **Adding a section scrolls it to the top** (2026-12-04): an Add on a list (its new element's heading, "[1]
  DirectDamage") or on an optional object (its heading) is scrolled to the top of the inspector's rows once they are
  rebuilt with it (`ContentInspector._pendingTopRow`, `Element.BringToTopOfView`), as far as the rows can scroll; a
  closed list opens first.

### Terrain as content (2026-12-09)

`PLAN-terrain-as-content.md`.
- **Identity is the Guid.** Terrain is the `Terrain.jsonl` table, read by TerrainModule's codec and named by Guid
  everywhere: `BuiltInTerrainIds`, `TerrainChange`'s `"tr"`, an area cell's `"ter"`/`"st"`. The built-ins' Guids sort in
  their old registration order, so runtime type ids, and the seeded world, didn't move. `TerrainRegistry` is filled
  once from the content's winning records and follows redirects. Registering a Guid twice throws: a terrain's
  definition is fixed for the session.
- **One effects list.** An `OnEachTarget` entry is a contact. An `AuraSourceGrant` is an aura every cell radiates,
  untimed, at most one per aura (`TerrainContentValidation`). The contact's tags, repeat and ground-contact body part
  stay per terrain. A cell may radiate several auras (`AuraField` keeps a list per terrain type).
- **The format changed with no reader for the old one.** Core's content version went to 4 and Areas' to 2. Master and
  the ExampleMod were rewritten, and the ExampleMod adds Moss, laid by its Example room.
- **Code-held users are declared.** World generation, Admin Mode's wall commands and the Map tab's previews each list
  the terrain they lay (`TerrainUsed`; an architecture test holds Game's to its source). The Workshop shows them as
  "Code" in Used By, which refuses Delete and Cascade for those terrains.
- **The aura definitions' codec is `AurasModule`'s.** Aura registration runs only in a build declaring it.

### Scrolls cast their spell; Intelligence scales spells; dodges and disabled grants (2026-11-26)

`PLAN-workshop-edit-actions.md`, Phases 0 and 1 (Decisions 1-3, 6, 7 and 11).

- **A scroll is its spell.** `ScrollActivator(SpellId, Spell)`: the Guid as its record names it (so a disabled spell's
  replacement never rewrites the line) and the spell it resolves to, decoded through the content's references
  (`ContentObject.Reference<ActionDefinition>`) as an aura grant holds its aura. Its targeting and timing are the
  spell's, the cooldown left out (a scroll is used up); its implied tags are a scroll's plus all the spell's, so
  `Trait.Dodgeable` and `Effect.Healing` carry over. `ItemDefinition` takes a scroll's effects from the spell whatever is
  passed; the item codec writes none and fails a scroll record holding any. Its activation effects are the item's own,
  never the spell's: **a scroll costs nothing but itself.** `ScrollContentValidation`: the spell has a `SpellActivator`
  and isn't a toggle. A scroll naming no spell doesn't decode, so mastery teaches a spell that exists and synthesises
  nothing.
- **The spell is fixed for the session.** Every reference source resolves it -- `GameContent` (redirects followed),
  `ContentStore` (the session's catalog: a crafted scroll may name a crafted spell), entity snapshots, the Workshop's
  workspace. `ContentCatalogLoader` registers a scroll's spell with it, and settles a save's actions before its items,
  so a scroll holds the spell the catalog does.
- **Later, recorded only:** a scroll holds its spell **at a set level** once spells have levels (a field with a default,
  no file changes); scroll skills are modifiers conditional on `Item.Consumable.Scroll`; a crafted scroll is a
  persistent item record naming a spell; a scroll with effects of its own, or several spells, is TODO.md's "Advanced
  Scrolls".
- **Intelligence scales every spell** (`SpellScalingEffects`, was `ScrollScalingEffects`): a 1x-4x multiplier over
  Intelligence 1-300 on maximum range, area and effect durations, for any use whose activator implies `Spell` -- cast,
  read from a scroll, a tome's, a mastered one. Not costs, not minimum range; NPCs by their own Intelligence.
  `ActivationEffectResolver.Apply` works out the duration multiplier itself, so actions and items share it; the
  breakdown reads "Intelligence (spell)" (`ValueContributionKind.SpellIntelligence`).
- **A dodge is what it does** (`Dodges.IsDodge`: its own effects hold a `DodgeActivation`), never Dodge's Guid, so an
  enhanced dodge -- an NPC's default, a learned one, a race's override -- goes on its key like Dodge
  (`ActionTargetingController.TryDodgeAtOnce` asks `Dodges.IsDodge` of the player's effective definition). A dodge steps one tile (`Dodges.StepTiles`); a longer range is refused
  until longer steps exist (TODO.md "Enhanced dodges").
- **A disabled action's grant is its replacement's.** `Catalog.ResolveId` (Engine) follows redirects; `EntityActions`
  takes every Guid it is asked about and every grant it holds -- the entity's own, applied parts', its blueprint's,
  Core, cooldowns -- as the action it resolves to, so an entity granted both is granted one action, listed once, with
  one cooldown, and a hotkey bound to the old Guid uses the replacement. Among grants resolving to one action, one
  naming it directly wins. Blueprint grants are never stored per entity, which is why this is done where grants are
  read rather than only where they are made.
- **The Workshop's index sees grants in code**: a blueprint's `Actions` as "grants it, in code" or, for a `Derived`
  recipe, "derives its own from it, in code" (`ContentReferenceKind.GrantsAction`/`DerivesAction`), beside
  `UsesActions`. Every shipped action is named by code, so Delete and Cascade are refused for all of them.

### Workshop compare with master (2026-11-15)

`PLAN-workshop-draft-to-master-compare.md`, Phases 0-4 (its research section holds what other editors do and what their
users report). Every editing tab compares its records with master's line, at the field, in a list and as previews.

- **One diff, over JSON, naming no layer.** `ContentRecordDiff` (`Cadence/Workshop/Editing`) compares two versions of a
  record as its codecs read them: an omitted field equals its default, key order and number spelling never matter, a
  tag set is a set, an unknown key or wrong-kind value compares as raw JSON. A list matches equal entries in order
  first, then equal ones moved, then pairs what is left in order as one entry changed -- in a polymorphic list only two
  of the same `$`, since an entry of another type is another entry (found in testing: a DirectHeal replaced by a
  DirectDamage read as one changed entry whose revert turned it back). A changed `$` on a single field is one change.
  The baseline is the caller's, so the mods plan's layer-against-layer view uses it unchanged.
- **Master is the only baseline.** `ContentRecordDocument.DifferencesFromMaster`, worked out once per change of the
  record or its master line; "since my last save" is undo's job. Values read through `ContentDifferenceText` (defaults,
  references by name, a member by its `$`), shared by the inspector's tooltips and Changes.
- **One revert path.** `ContentRecordRevert` puts one difference back; the inspector's `<` button, Changes' right-click
  and Revert All (`record.Restore(masterLine)`) are each one undo step through the tab's `Table.Apply`. A row's revert
  button's place is kept whether shown or not, so a control never moves; rows have no Unset button (dropped in
  testing as noise: revert, Delete and editing cover it).
- **Where it shows.** The inspector marks a changed row and every heading above it (a bar, never red/green), counts
  what a closed heading hides, and gives a removed list entry or unknown key a dimmed label-only row in its place;
  "Changes only" (a `RecordViewOption`, a checkbox right of the command bar) hides the rest, decided when rows are
  built. The bottom panel's Changes lists the selected record's differences; To Publish (a tab of its own, since an
  editing tab always has a selection) lists every record a publish would write, refreshed on `ProblemsVersion`. Its
  tiles are grouped: Error List and To Publish (the whole Workshop), a gap, then the selected record's.
- **Master moved on disk.** A publish compares each record's line on disk with the one it was opened with
  (`ContentSaveEntry.OpenedMasterLine`); a difference keeps the record in Drafts, writes nothing over it, and offers
  Reload Master, which takes the line found as the baseline and keeps the edits -- so Changes shows what publishing
  would undo. Reload stays manual until a three-way merge exists (TODO.md).
- **Compare Previews** is a DynamicHud window (not modal, fits its contents, so not resizable) with the tab's own
  preview three times: Master, Draft, Unsaved. A version that is missing, doesn't decode or equals one to its left reads
  as a line instead; Draft and Unsaved are coloured against master through the preview's own comparison
  (`ShowComparedDefinition`; Item Details' better/worse), master never. It refills on every selection and edit, and is
  reopened when the tab's windows are rebuilt.

### Workshop browser filters (2026-11-15)

`PLAN-workshop-browser-filters.md`, Phases 0-4 (its decisions and what other tools do are there). Every browser --
Items, Actions, Auras, Map and Sprites -- narrows its list by a filter menu beside its search box.

- **Engine-side, for the inventory too.** The model and both controls are UIEngine's (`Cadence/UIEngine/UI/Filtering`)
  and name no IDE or game concept, so the game's inventory can host them under `GridControl` unchanged:
  `ListFilter<TItem>` (groups, a `ListFilterSelection` -- a bit per choice, a version, a change event, its ids out and
  in -- matching, and the count a flip of one choice would leave), `ListFilterButton` (reading ⛛, U+26DB -- Unicode has no funnel, and the solid triangles read as a dropdown arrow -- then the count checked, "⛛ 2"; opens the menu in the shared
  `Dropdown`, a tab stop keyed like `MultiChoiceField`) and `ListFilterChips` (the checked choices as a wrapping row,
  Clear last, no height while empty, its height through `SetSize` so the host hears `Resized`). The model holds no
  items: the host passes its list whenever it asks (`ListFilterMenuSource<TItem>`), and matching one item allocates
  nothing. Only `BrowserFilterStore` (`Cadence/Workshop/Browsing`) is the IDE's.
- **Two kinds of group.** Show only is all-of: independent facts, each checked one must hold (Draft + Has errors is the
  drafts with errors). A value group (Source, an item's Type, an action's Timing, a map record's Kind, a sprite's Kind)
  is any-of: a record has one value, so any checked one matches. Across groups, and with the search, everything must
  hold. The heading says which ("Show only", "Source: any of").
- **One state rule for markers and filters.** `ContentEditingTable.StateOf` works out a record's `ContentRecordState`
  (Unsaved, Draft, Disabled, Replaced, Deleted, HasErrors, DiffersFromMaster) in one place; the row's markers
  (`ContentRecordMarkers`), the Show only choices (`ContentRecordFilters`) and the To Publish list read it, so a marked
  row and its filter can never disagree (see "Workshop browser row symbols" for the two markers a row leaves out). A
  mod's record is none of them.
- **Counts, never per frame.** Each unchecked row shows how many records checking it would leave, over what the search
  left; a checked row shows none, and a choice that would leave nothing is disabled unless checked. Counts are worked
  out when the menu opens and after each change -- the open `Dropdown` takes the new rows on its next Update
  (`ReplaceOptions`), keeping its place, scroll and highlight, so no row is rebuilt inside its own click.
- **Never typed.** The checked choices are the one state; the menu and the chips are two views of it, and the search
  box holds only what was typed. A choice's id (`show:draft`, `source:mod:ExampleMod`) is only its name in the saved
  file.
- **The browser** (`RecordBrowserTab`) lists what `BuildSections(search)` returns less what the filter removes,
  dropping emptied headings, so no tab's sections builder changed; the title reads "Items (4 of 13)" while anything
  narrows it, and a list narrowed to nothing says what narrowed it with Clear filters. A selected record the list
  doesn't hold stays selected and is pinned above the list, its last symbol a red 📌 (a TODO mark is a green one) -- one rule for a filter, the
  search, an edit, New and navigation. In a tab with folders, a closed folder hides a record the same way (see "Folders in lists").
- **Kept per user, per game, per tab**: `%LOCALAPPDATA%/Cadence/Workshop/<game>/browser-filters.json`, the host's
  `WorkshopHostOptions.BrowserFiltersPath` through the shell to each tab's `WorkshopTabContext.BrowserFilters`, written
  on every change; a saved id the tab no longer offers (a mod removed) is dropped and the file rewritten as the tab first
  opens. The search text isn't kept.
- **Giving a tab a group.** Override `RecordBrowserTab.FilterGroups` (an editing tab: `TableFilterGroups`, between Show
  only and Source). Value groups come from `RecordFilterGroups.OneOf` over the same rule the browser groups by
  (`ItemBrowserSections.HeadingOf`), never a copy; Source from `RecordFilterGroups.Source` with the tab's own way of
  naming a record's mod. A predicate is built once per group and must not allocate. A tab that lists its records some
  other way hosts `ListFilterButton` and `ListFilterChips` itself, and listens to the chips' `Resized` only once
  whatever sits under them exists: checked choices lay the chips out as they are added.

- **Cost in a long list** (2026-12-22; Debug build, drawing not included): in the Sprites tab, 1,810 records, a search that
  lists nearly all of them, or clearing one, is one frame of 36-79 ms, checking or clearing a filter 44-98 ms, and a search
  leaving a few hundred rows 4-16 ms. Sheets costs about the same. Every record still gets a row element each time;
  building rows only for what is in view was dropped as not worth it, because `BeginLayoutBatch` had already removed the
  slow part (laying the whole list out again per row). Measure again if a list grows to several times this.

### Folders in lists (2026-12-22)

`PLAN-workshop-sheet-and-sprite-folders.md` (its decisions are there). The Sheets and Sprites tabs list their records in
folders the user makes, renames, deletes and drags records between. A folder is a heading over a part of the list that
closes: one level, an item in one folder or none, the items in none last, under a line.

- **UIEngine's, for any list** (`Cadence/UIEngine/UI/Folders`), naming no record and no IDE. `ListFolders<TKey>` is the
  model: folders by Guid, and which one each item's key is in, so an item can't be in two. `FolderedList<TItem, TKey>`
  fills a host's window: headings, the host's own rows, and any rows the host wants above them (`AddLeadingRows`: the
  pinned row). `ListFolderMenu` makes the menu options and `FolderedListDragging` the drags. The Control Gallery's sample
  is a second host, over plain strings with no undo.
- **Every change goes through `IListFolderEdits<TKey>`**, so a drag and its menu option can't differ. A host with undo
  supplies its own; `DirectListFolderEdits` changes the model at once. `MoveRefusal` says why items can't be moved: the
  option is disabled with it, and the drag's ghost shows it while every drop is refused.
- **Matching and shown are two facts.** The title, the filter counts and "No sprites match" count every match. The keys,
  Shift ranges, Ctrl+A, the hidden count and pinning go by the rows shown, so Ctrl+A then Delete never touches a record in
  a closed folder. Closing the selected record's folder pins the record above the list.
- **What is open.** A search or filter shows each folder with a match open, and clearing it restores what was open plus
  the selected record's folder. Going to a record opens its folder (`TrySelectRecord`, `SelectRecords`), which is what
  every link, undo and "Select..." uses. Open folders last while the Workshop runs, a save's rebuild included.
- **Rows are made only in `FolderedList.Update`**, which the host calls outside the window's own update. A heading or row
  may ask for a change from inside its own click.
- **A drag selects as a click would, once it is a drag**: an unselected item is selected alone past the tap threshold,
  which makes its row again under the drag. The payload therefore holds keys, never rows.
- **A tab turns folders on** with `ContentEditingTab.HasFolders`; its sections then lose their headings
  (`RecordBrowserSections.WithoutHeadings`). No other tab changed.
- **Kept beside the content** in `Content/Workshop/RecordFolders.jsonl` (`RecordFolders`), checked in and never read by the
  game: a line per folder and a line per record in one, so a move changes one line. The first file was written once from
  the folders on disk, and no code makes folders from disk, so a deleted one never comes back by itself.
- **One interface for what the editor keeps about records**, `IKeptBesideContent`: the TODO marks and the folders. The
  workspace undoes, saves, forgets records gone for good and lists unreadable lines through it; a third would be one more
  entry in `ContentWorkspace.KeptBesideContent`. Folders count what is unsaved per change, since comparing 3,700 lines
  each time the shell asks would cost more than the change.
- **Undo restores a step's changes last first**, so a delete takes the records out and then the folder, and a new folder
  is made before anything goes in it. What a save drops of a record gone for good (its folder, its TODO mark) is put back
  when an undo makes the record again (`IKeptBesideContent.PutBack`).
- **New records start outside folders**; a duplicate joins its original's in the same step. A record only a mod supplies
  can't be moved: its line would be checked in for everyone, whoever has the mod.
- **Cost** (Debug build, drawing not included; the real tabs, medians of 12, the first time up to about twice as long):

  | | Sprites, 1,810 | Sheets, 1,780 |
  |---|---|---|
  | Open the largest folder (250 and 244) | 10 ms | 16 ms |
  | Open All | 42 ms | 42 ms |
  | Delete the largest folder, all open | 47 ms | 51 ms |
  | Undo that | 58 ms | 55 ms |
  | Go to a record in a closed folder | 15 ms | 18 ms |

  Open All costs what listing everything cost before folders. Undo first took over 100 ms, nearly half of it the command
  bar asking whether each of the 250 records it selects may be deleted, with a pass over every reference per record. What
  names a set of records is now one pass for them all (`ContentWorkspace.HeldRecordsNaming`), so selecting 250 records
  takes 5 ms rather than 55 in any tab.

### Workshop browser row symbols (2026-11-17)

`PLAN-workshop-browser-row-symbols.md`, Phases 1-2. A browser row shows its record's state as small coloured symbols
instead of bracketed text, and the filter menu's Show only rows and their chips show the same ones.

- **One table.** `ContentRecordMarkers.SymbolOf` is the one place a marker's glyph, colour, tooltip and filter label
  live (`ContentRecordMarker`: Unsaved ✎ dark green, Disabled 🚫, Replaced ↪, Deleted ✕ and Has errors ⚠ red, Draft 📄
  black). The row (`ContentRecordMarkers.Of`) and the Show only choices (`ContentRecordFilters.ShowOnly`: label, icon,
  tooltip) both read it. Each symbol has a sprite name, null for now, for art to replace the glyph.
- **The glyphs are Symbola's.** DroidSans has none of them; `FontService` loads Symbola-Emoji as the fallback, which has
  every one but ⊘ and ⦸ (why Disabled is 🚫). Check a new glyph against Symbola's character map before using it.
- **A marker another one says is left out of the row**: Replaced says Disabled, and Unsaved stands for Draft. The filters
  still read the state, so Show only > Draft lists an unsaved draft whose row shows only ✎, and Disabled lists the
  replaced records too. `Replaced` is a state of its own (disabled with a replacement, in `StateOf`), so its filter and
  its marker read one rule.
- **Tooltips.** Each row symbol is its own element (`RecordRow`: an `IconElement` per symbol, packed against the
  row's right end) with its own tooltip, Replaced's naming the replacement; the name says the full name, and only when
  it is cut (`Label.ShowsFullTextWhenCut`). A chip and a menu row carry the choice's tooltip -- the same text, Replaced's naming no
  record -- and a choice without one keeps "Remove filter".
- **The row** is `Builders/Browsing/RecordRow`, out of `RecordBrowserTab`: icon, the name cut with "..." to what the
  symbols leave, the symbols, greyed with a dimmed row (their colours blended toward `DimmedRowTextColor`). The pinned
  row's last symbol is a red 📌 (`BuildersPalette.PinnedMarker`), the browser's own, not a content marker; TODO's is green.
- **UIEngine pieces**: `GlyphIcon` (a glyph and colour; `Blank` keeps a column); `DropdownOption.Icon`/`TooltipText`,
  where any row with an icon makes every row keep its place; `ListFilterChoice.Icon` and its `TooltipText`, shown on the
  menu row and the chip, each as an `IconElement` child (see "Control content").

### Control content (2026-11-17)

`PLAN-control-content.md`, Phases 1-3. What makes a control pressable is separate from what it shows, and what it shows
is ordinary child elements laid out like a window's -- the WPF/Qt shape (a pressable base under `Button` and `Toggle`),
with SwiftUI's menu (a checkbox row is a toggle in a menu).

- **`PressableElement`** (UIEngine, abstract) holds hover (`IsHovered`), press (`SetPressed`, `OnPressedChanged`),
  disabled (never hit-tested while disabled, so its children take nothing either) and keyboard activation (Space,
  `OnActivated`). `Button` (an action: bevel, hover darkening, `IsSelected` holding it inset, `RestingBorderStyle` for a
  tab strip's raised open tab) and `Toggle` (a choice: `IsOn`, its checkbox `Raised` or `Flat`) derive from it. A
  pressable always holds children, with no padding of its own unless its builder sets one.
- **Content is children.** There is no text, icon or row mode on `Button`: the shorthands add children -- `SetText` (a
  centred `Label` filling it), `SetIcon` (an `IconElement` filling it), `ShowKeyLabel` (an outlined `Label` in the top-left
  corner, the HUD's keys), `Toggle.SetLabel` (a centred `Label` after the checkbox). `Button.Text` reads `SetText`'s.
  Content drawn inside a disabled control greys itself (`PressableElement.IsHeldByDisabledControl`), so a control never
  pushes its state into its children.
- **Hover and press go to the nearest pressable above what was hit** (`Element.HitTestInsideChrome` wraps a child's plain
  click as `ElementInteraction.PressableClick(hit, pressable)`), the rule a click already followed. A click is still
  offered to what was hit first and bubbles to the control. A tooltip belongs to the deepest element from the hit up to
  the control that has one (`UiInputController.TooltipOwnerOf`), so a symbol inside a row keeps its own. A Button press
  never takes focus or opens a double-click pair; any other pressable (a toggle) is focused itself.
- **Tiling** grew three things on the one layout pass: `ChildGap` between tiled children, `ChildCrossAlignment`
  (`Start`/`Center`/`End`, whole pixels, Start when a child doesn't fit), and one `FillsRemaining` child per parent that
  takes the main-axis space the others leave -- only under a Fixed or Fill parent that doesn't scroll along that axis
  (a WrapContent parent has nothing left over, so there it keeps its own size). The filler is measured after its
  siblings, re-measured whenever one changes (`OnChildLayoutChanged`), and a child after it is offered the filler's space
  back so it can grow. A parent with no filler pays nothing: `_hasAddedFillsRemainingChild` gates every lookup.
  `LeadingTileInset` is space an element keeps before its tiled children for what it draws itself (a toggle's checkbox).
- **`Label`** is one line: font, colour, cut with "..." to its width, its text measured once per text or font change
  and the cut made once per text, font or width change (`KeyedCache`s). Transparent and WrapContent unless built
  otherwise; `IsCentered` (ink-centred, a button's), `IsOutlined`, `IsBold`, `DisabledTextColor`,
  `ShowsFullTextWhenCut`. Not a `Window`, so a row of them stays cheap; `TextWindow` stays for wrapped and scrolling
  text. **`IconElement`** is a sprite by name, else a coloured glyph (`FontChrome.IconGlyphFontFraction` of its height
  unless a font is given), through `SpriteOrGlyphRenderer`.
- **A menu row is an ordinary control.** `Dropdown` builds each option as a `Button`, or for a checkbox option a `Toggle`
  with a `Flat` checkbox, holding the icon (when any option has one), a filling label and the hotkey or count. Rows are
  built WrapContent, then all fixed at the widest (`Element.SetFixedSize`), so widths come from layout -- there is no
  `MeasureWidth`, and the controller shows the menu before placing it by its real size. Which row is current is the
  menu's to know: its rows are transparent and draw no hover (`Button.ShowsHoverHighlight` false), and `Dropdown.DrawContent`
  draws the row fills, the highlight and the mark behind them (`HighlightedIndex`, `MarkedIndex`, `OptionRows`). A row
  under a heading in a menu that indents is indented through its `ContentIndent` (see "Context menu").
- **Chips** are the same: a WrapContent button holding an icon, a label and the "X", then fixed at `ChipHeight`; the row
  of chips is as tall as the lines they took. **`RecordRow`** is a Horizontal row of an `IconElement`, a filling name
  `Label` and the symbols.
- **Where it is not used**: `ListView`, tooltip rows and anything that can list thousands draw their own rows. A bounded
  list -- a menu, the chips, a browser's rows -- builds elements. Recycling rows is not part of this.
- **Tabs are buttons.** The game's `TabbedContent`, the Workshop's tab strip, its command tiles and bottom panel, and the
  Debug tab's switches (`DebugTabElements.CreateTile`) are `Button`s, so they darken on hover with every other control.

### Formatted text (2026-12-01)

(`PLAN-formatted-text.md`.) One text can hold bold, italic, underlined, struck-through and coloured parts, on one line or
wrapped, in every UIEngine control.

- **The value is `FormattedText`** (`Engine.Text`): immutable, the plain characters (`.Text`) plus sorted style ranges.
  Searching, sorting, saving and copying use `.Text`. A `string` converts to one and **is never read as markup**, so a
  name or typed text is safe anywhere. `null` stays null only through `FormattedText?`: where a `FormattedText` meets
  `null` in `?:`, `??` or a `switch`, write `default(FormattedText?)` (the nullable warning fails the build otherwise).
- **Markup is asked for.** `Parse` reads authored text. `Format($"...")` reads the literal parts and inserts each value
  as it is (a `FormattedText` value keeps its formatting). `FormattedTextBuilder` needs no markup. When the result is
  itself kept as markup, such as a generated description, put names in with `EscapeMarkup` (tomes, loot boxes).
- **The tags** are BBCode: `[b]`, `[i]`, `[u]`, `[s]`, `[color=Name]`, `[color=#RRGGBB]` or `#RRGGBBAA`, each closed by its
  own name, the last opened first; `[[` is one `[`. A mistake is shown as written and never throws. `TryParse` lists them.
- **A colour name stays a name** until it is drawn, when `TextColorPalette` (`ElementServices.TextColors`) gives its
  colour. A name with none is drawn in the text's own colour and reported once. So a palette change needs no new layout.
- **`TextLayout` is the one layout**: single line, cut with "...", hyphenated wrap (read-only text) or exact wrap
  (`TextBox`). Every line is as tall as the regular face's, a change of style is never a place to break, and no line,
  click or caret lands inside a character (`TextCharacters`: Unicode grapheme clusters). It maps points to characters
  and back. A holder keeps it in a `TextLayoutCache`, so nothing is parsed or laid out per frame.
- **Faces** are `FontFamilyFiles`, the host's (`GameFontFamily`): Droid Sans, Droid Sans Bold, and either slanted for
  italic, because Droid Sans has no italic. A face falls back to the regular face first, then Japanese and Symbola. The
  bold file has only 207 characters, so bold text can show one letter at normal weight. Faces share a baseline.
- **`TextLayoutRenderer` draws every layout**, snapped to whole pixels once for the block, all outlines before any
  fill. A disabled control ignores the text's colours.
- **Text can hold a sprite**: see "Icons in text" below.
- **Controls take `FormattedText` wherever they show words** (`ControlsTakeFormattedTextArchitectureTests` lists each
  `string` left, with why).
- **The spaces that end a paragraph stay on its last line**, however many there are, so they can run past the box. A
  multiline `TextBox` draws its caret and highlights no further than its right edge, while every index stays its own,
  and a `TextWindow`'s sideways scroll range leaves them out (`TextLayout.DrawnWidthWithoutTrailingSpaces`).
- **Text boxes** keep their formatting through edits and undo. Typed and pasted text is never read as tags, and takes
  the style of the character before it. Copy and Cut give plain text. A frame's typed text arrives as one string with no
  half of a surrogate pair: FNA raises each `char` on its own, and measuring half an emoji throws in FontStashSharp.
- **Content**: an action's or item's Description and Summary, and an aura's Description, are `ContentField.Markup`. They
  are stored and held as strings, and what shows one calls `Parse`. Names stay plain.
  - `GameTextColorNames` lists the colour names (damage types, Positive, Negative, Emphasis and the loot box rarities).
    Core declares them (`ContentTypeDeclarations.DeclareTextColor`), and Presentation's `GameTextColors` gives each its
    colour. `ContentMarkupTests` holds the two equal and requires a name for every damage type.
  - `ContentObject` checks every Markup field as a record is read, before its codec runs, so no codec can skip it. A
    mistake, an unknown colour name included, fails the record at its line and column, whatever is escaped before it
    (`JsonStringText`). Only the record's first mistake is reported: a layer's left-out count is its number of failures.
  - The Workshop lists every mistake at its field, with its line and character in the text.
  - `ContentMarkupValidation` is the same rule for definitions made in code, in every build and in `ContentChecks`. A
    crafted definition with a mistake becomes a draft, not a saved record the next session can't read.
- **A stat line is one element** (`ActivatableDetailsSections.AddStatLine`): its text and its coloured suffix. It was
  the only line built from several text elements. Left alone: an ability score row, which cuts the name in its middle,
  and floating text, which draws its critical marker on the map itself.
- **Measured** (Release, a 5,000-row `ListView`): plain rows 0.34 ms a frame (0.32-0.33 before), fully formatted rows
  0.92-1.22 ms, and setting the rows 0.02-0.04 ms (42-46 ms before). The `phase-performance-testing` A/B was not run.

### Icons in text (2026-12-25)

(`PLAN-damage-type-icons.md`.) A sprite can stand in any formatted text. The first use is a damage type's icon before its
name, so a player who can't tell the colours apart can still tell the types apart.

- **An icon is one ordinary character with a style.** `FormattedTextBuilder.AppendIcon(spriteId, glyph, style)` appends the
  glyph with `TextStyle.Icon` set. So `.Text`, search, sort, copy, the caret and cutting need no special case, and the glyph
  is what is drawn when there is no sprite. Rejected: an image run that `.Text` leaves out, which would have made every
  index into the text need translating.
- **An icon is a square as tall as the line** (`ITextMeasurer.IconWidth`), with or without its sprite, so a line is the same
  width whichever art is installed.
- **Layout.** No line breaks between an icon and its word. A line ends with an icon only when it has room for nothing else.
  Icons side by side stay separate. "..." after one is ordinary text, and so is what is typed after one.
- **Drawing.** A sprite keeps its own colours, has no outline, and is grey in a disabled control. A glyph takes the text's
  colour, never bold.
- **A sprite shown at text size is shrunk ahead of time** (`SmallSprites`, `SpriteSheetService.GetSmallSprite`). Sampling a
  mipmapped sheet at 14 px blends two copies, neither of that size, and looked fuzzy beside the text. Each pixel is instead
  the average of exactly the art it covers, worked out once per sprite and size from the sheet's file. The cell's empty
  margins are cut off first, so the figure fills its square. No small art is drawn or registered. Extra sharpening was
  tried and left out: it made the poison sprite noisy.
- **Measured** (Release, 5,000 formatted cells, layout and draw calls without the graphics card's part): no difference beyond
  the noise between runs. A laid-out cell takes about 530 bytes more. The `ListView` benchmark above was not repeated.

### Tab order (2026-12-01)

Tab from a focused control often went to the window's first control instead of the next one, for four reasons:

- **A press changed the order.** It raised the nearest `Window` to the end of its parent's child list, so a clicked text
  box became the last tab stop. `Element.RaiseToFront` now moves only an element the user can move or resize, and never
  in a tiled parent. `UiInputController.RaiseToFront` offers it to what was hit and every element above, so a press
  inside a movable child raises that child. A fixed child keeps its place in the draw order too.
- **Focus went past the control.** `SetFocus` goes from a container to its first focusable child, and it treated a
  button, toggle or filter button as a container, so its `Label` got the focus. Now a tab stop keeps the focus itself,
  and a `Label` never takes it, so Tab into a window and Enter in a text box skip captions. A press on a plain label
  clears focus, as a press on an icon does.
- **Some controls take focus but aren't tab stops.** Tab from a read-only text box or a `ListView` changed windows.
  `Element.IsTabStart` (every tab stop, plus those two) is where Tab can move on from. `CollectTabStops` takes the
  focused control as `start`, which puts it in its own place among the tab stops. Tab still skips both, and from the
  map or a plain window it still changes windows.
- **A click on a `ToggleList` toggle cleared focus.** It now focuses the toggle. A `GridControl`'s toggles still don't
  take focus from a click: the first focusable control in a game window's grid row must stay its search box.

A click on a button still leaves focus where it was, so Tab goes on from there.

Tests: `ControlGalleryTabTests` (clicks every tab stop a click can focus, with Tab and Shift+Tab from each, and walks
them all) and `RaiseToFrontTests`.

### Tooltips are only to be read (2026-12-01)

- **`UiLayer.Tooltip` is the topmost layer**, above `User` and `ContextMenu`, so a context menu row's tooltip isn't hidden
  behind the menu. Menus must stay above drag feedback and cursor text, so those are now under a tooltip too. Most
  tooltips hide during a drag; the armed hotkey's summary doesn't, so a dragged item passes under it.
- **While a menu is open, only a tooltip for something in it is visible**, so none covers a menu it isn't for (the armed
  slot's summary was over that slot's own menu). `TooltipController` keeps any other as last shown, and shows it again
  once the menu closes; `UiInputController` has it check every update. It lays out a hidden tooltip without showing it
  first, because each change of `IsVisible` hit-tests the cursor again. A popup of its own (`ResourceBarHoverPopup`)
  reads `UiLayerStack.HasOpenMenu`. The hotbar also gives its summary up while a menu is open, so it comes back even
  after a menu row's tooltip has replaced it.
- **A tooltip added in menu mode is never a menu window**, or Escape would stop at it and leave the real one open.
- **Nothing in it is ever hit** (`UiLayerStack.HitTestLayersDescending` leaves it out). A menu row's tooltip can cover the
  rows below it, and they can still be hovered and clicked.
- **A tooltip has no controls, context menu or tooltip of its own** (`TooltipContentRule`). `UiLayerStack.Add` accepts
  only a `Tooltip`, or a plain `Window` or `TextWindow`, and throws if it has children, title buttons, `TooltipText` or
  `OnRightClicked`, or can be focused, moved, resized, closed or minimized. Until it leaves the layer, adding any of the
  first four to it throws. A tooltip that shows more than text hosts an `IElementContent` that draws itself, as
  `ResourceBarHoverPopup` does.
- **The rule follows the layer, not the name.** Item Details and Action Details open on hover too, but they are windows
  in `DynamicHud` with controls and tooltips of their own, so it doesn't apply to them.
- Tests: `TooltipLayerTests`, `HotbarControllerTests` and `PlayerHealthBarContentTests`.

### Tooltip indicators (2026-11-24)

An element that has a tooltip can say so with a "*" just after its text, for menus and panels where nothing else says
one is there.

- **Opted into per use**: `Element.ShowsTooltipIndicator`, false by default and reset when the pool reuses an element;
  drawn only while `TooltipText` is set, so a row whose tooltip comes and goes (a `FieldRow`'s, a cut `Label`'s) needs
  nothing more. `Element.Draw` draws it last, over the children and scrollbars, ink-centred in a
  `WindowChrome.TooltipIndicatorSize` square, in `FontChrome.TooltipIndicatorFontSize` and
  `WindowPalette.TooltipIndicatorColor` (amber, read on light and dark panels).
- **Placed after the text**: `Element.TextEndPosition` is where an element's text ends on screen -- the right end of its
  last line, at that line's top -- and the square sits `WindowChrome.TooltipIndicatorGap` after it, kept inside the
  element or its parent, whichever reaches further right (an element sized to its text, WrapContent -- Item Details'
  tags line -- has no room of its own after it). Each element that draws text answers it from what it draws, its widths cached: `Label` (its shown text),
  `TextWindow` (its last wrapped line), `FieldRow` (its label), `FieldSectionHeader` (its title, held short of buttons
  that follow it) and `PressableElement` (its filling label, else its first: a menu row, a button's text). An element
  with no text (null) puts it in its top-right corner.
- **Who opts in**: `FieldRow` and `FieldSectionHeader` (the Workshop inspector, Admin Mode's edit rows), every
  `Dropdown` row (context menus, dropdown lists, the filter menu), and Item Details' lines with a tooltip (stat lines,
  tags and restrictions).
- **Never** on item grids, the hotbar, HUD buttons, the map, browser row symbols or chips: what the player hovers anyway.

### Keys for lists and the Workshop browser (2026-11-17)

A browser's list and its inspector take keys, as gestures for what a click or a command already does.

- **A key press bubbles.** `Element.OnKeyPressAction` returns whether it took the key; `UiInputController` offers a newly
  pressed key to the focused element, then to each ancestor, nearest first, until one takes it -- the DOM's and WPF's
  keydown. The default runs `Element.OnKeyPressed` (a settable owner hook, like `OnRightClicked`, cleared on close), so a
  window takes keys for everything in it without a subclass. A focused `TextBox` takes every key (its own are hotkeys:
  caret, Delete, Home, End), and while a dropdown list is open no key goes past the focused element, so nothing behind
  the list or the filter menu acts on a key meant for it. A control takes only its own (Space for a pressable;
  Space/Enter/Down to open a dropdown, multi-choice or filter button) and returns `base` otherwise.
  `IElementContent.HandleKeyPress` returns whether its content took the key.
- **One rule for a list's moves**: `ListKeyNavigation.TryMove` (UIEngine) -- Up/Down a row, Page Up/Down a page, Home/End
  to either end, stopping at the ends; from no selection Down, Page Down and Home go to the first row, Up, Page Up and
  End to the last. `ListView` (the bottom panel) and the record browser both use it.
- **The browser** (`RecordBrowserTab`): its list window is focusable and a click or right-click on a row focuses it;
  the browser window's `OnKeyPressed` takes the moves over the records the list holds (never a heading, the pinned row
  or the empty-list message; a page is the rows the list shows), Insert as New does (a tab with `NewRecordLabel`), and
  a selected record's command by `RecordCommand.Key` -- run as its button runs it, or, disabled, its tooltip (the
  refusal) on the status line. Only Delete has a key (`ContentEditingTab`), so a deleted record's Restore takes none; the
  key shows beside the option in the row's menu ("Del"). The search box keeps its keys, being a text box.
- **The inspector**: its window's `OnKeyPressed` takes Home and End, focusing its first or last tab stop
  (`Element.CollectTabStops`, the order Tab walks, shared with `UiInputController`) and bringing it into view -- from a
  focused toggle or dropdown in it, or the inspector itself; a focused text box keeps them for its caret.
- **Typing** in a focused `ListView` selects the row it finds (see "Type-ahead"). The record browsers have none: they
  draw their own rows and have a search box beside them.

### Type-ahead (2026-12-08)

Typing finds an item by the start of its text in an open list, a closed `DropdownField` and a `ListView`
(`PLAN-dropdown-type-ahead.md`), as WPF's `TextSearch`, Chromium's `<select>` and the WAI-ARIA listbox do.

- **One search, `TypeAheadSearch`** (UIEngine), owned once per user -- the `DropdownController`, each `DropdownField`,
  each `ListView` -- over its items through `ITypeAheadItems` (count, text, whether it may move there). A single
  character, or a run of the same one, cycles: the next item after the current one starting with it. Any other search
  is a prefix looked for from the current item inclusive, so "gr" stays on Green while it matches. Both wrap. No match
  moves nothing and keeps the character until the reset. Matching is a prefix of the item's text without markup
  (`FormattedText.Text`), leading whitespace ignored, case- and accent-insensitive in the current culture. A space is
  part of a search under way, otherwise ignored (so Space keeps its meaning). No Backspace; nothing typed is shown.
- **Reset**: after twice the OS double-click time with no character (`TypeAheadSearch.StandardResetMilliseconds`,
  WPF's rule; 1 s at Windows' default), in real milliseconds; and by each user when what it searches changes.
- **What a match does**: an open list highlights it (`Dropdown.HighlightOption`), never chooses or opens a submenu
  -- Win32's access-key rule (a unique letter chooses) was rejected as an unexpected action; a closed field chooses it
  at once, as its Up/Down do, raising `SelectionChanged` only for a different option (an edit, so an undo step, in the
  Workshop); a `ListView` selects it as Up/Down do, searching the order shown by `TypeAheadColumnIndex` (the first
  column by default; the Debug tab's frame costs search Item), never activating or clicking it.
- **Which**: every open list but one owned by a text box (`SearchableChoiceField`, whose typing narrows it), and the
  deepest menu of a chain; an enabled `DropdownField` with choices; an enabled `ListView` with rows. Not a
  `MultiChoiceField` (no one choice to move to) or a filter button.
- **Resets by user**: the open list on its opening or closing, a submenu opening or closing, replaced options and the
  navigation keys (the pointer moving the highlight doesn't; the next character searches from it); the field on its
  list opening, Up/Down, new choices and focus lost; the list view on new rows, columns or sort, the navigation keys
  and focus lost.
- **Typed text** comes from `TextInputEXT`, so layout, Shift and accents are the OS's. "Something takes typed text" is
  one rule, `UiInputController.IsTakingTypedText`: the focused element's `Element.TakesTypedText` (a `TextBox`, the
  field, the list view) or `DropdownController.TakesTypedText` (a type-ahead list is open). `SyncTextInput` starts and
  stops the OS's text input by it, on focus changes and at the end of every update. Typed text goes to an open
  type-ahead list before the focused element, so a context menu over a focused text box takes it, as in Windows.
- **Hotkeys**: `IUiInputHandler.HandleKeys`'s `isTakingTypedText` holds printable hotkeys back while anything takes
  typed text (a `firesWhileTyping` one still fires: F12, the Workshop's shell commands), and `MapWindow.IsTakingTypedText`
  keeps Space from pausing. A field or list view keeps focus after a click, so letters stay typing until focus moves.
- Tests: `TypeAheadSearchTests`, `DropdownTypeAheadTests`, and `ListViewAndModalDialogTests`' typing cases.

### The Workshop Controls tab (2026-11-17)

`ControlGalleryTab` (`Cadence/Workshop`) holds one of each UIEngine control, each wired to the status line, for trying a
control before an editor uses it. A control added to UIEngine gets a row here.

- **Groups**, each opened by a `TextDivider` heading: Text entry (text boxes, numbers, colour, free-text choice), Choice
  (buttons, dropdowns, searchable and multi-choice, toggles, `ToggleList`), Lists (`ListView`, `ListEditor`), Layout
  (`SplitPane`, a tiled row showing `ChildGap`/`ChildCrossAlignment`/`FillsRemaining`, a line `TextDivider`, `Folder`,
  `FieldSectionHeader`, `FieldRow`s), Feedback (a hover `TooltipText`, the context menu with headings, a disabled row, a
  checkbox row and a submenu, `FractionBarElement` with -/+ buttons, `ModalDialog`), Filtering (`ListFilterButton` over a
  basket of fruit with `ListFilterChips` under it, `GridControl`).
- **Look**: the panel is `WindowPalette.PanelBackgroundColor`, as an editor's inspector is, because `FieldRow` and
  `FieldSectionHeader` draw their labels in `ControlLabelTextColor` (white), which vanished on the old light panel;
  captions are that colour too, and an editable control is `EditableControlBackground` under `BodyTextColor`, as
  `FieldRow` creates its own. A `TextWindow`'s default content colour is the dark panel's, so a text box created without
  one draws black text on near-black.
- **Sizes**: one row is `FieldRow.RowHeight` and the caption column `FieldRow.LabelColumnWidth`, so the field rows line up
  with the captions; a taller control is a whole number of rows. A `Folder` opens downward over nothing: the rows under
  its icon are kept free for its entries.
- `Workshop.Tests/ControlGalleryTabTests` opens the tab through a real `UiInputController` and clicks a few rows.
- **Control fixes found here** (UIEngine, so every user has them):
  - A field's text starts `WindowChrome.ControlTextInset` (3) in from its content edge on both sides: `TextWindow`'s
    `LinePadding`, `DropdownField` and `MultiChoiceField`. The two choice fields hold no children, so they build with
    `CanContainChildren` false: a caller asking for a container no longer adds `ContentPadding` before their text.
  - A `Toggle`'s label is drawn from its left edge, never centred in the space after the checkbox (a `ToggleList`'s labels
    started wherever their width put them).
  - `ListView`: Ctrl+C, focused, copies the selected row, its cells joined by tabs (`ListView.ClipboardTextOf`).
  - `ListEditor`: the rows scroll in a host of their own and the add button sits below it, always shown; a text box
    focused in a row is submitted (`TextBox.Submit`, Enter's event) before a button's request is raised, so the rebuild
    never loses what was typed -- the owner keeps it from `TextSubmitted`.
  - `SplitPane`: a 1-pixel black line down the splitter's middle, so it reads as the edge to drag.

### Keyboard and editing basics for UIEngine controls (2026-11-17)

From a comparison with standard toolkits; what is still open is the TODO "UIEngine controls: what standard
toolkits have that ours don't". `Tests/UIEngine/KeyboardControlTests` covers each.

- **TextBox**: Ctrl+Z undo, Ctrl+Y and Ctrl+Shift+Z redo, and Undo/Redo in its context menu. An edit is kept as
  the text, caret and selection before it (`TextEditSnapshot`, 100 steps); typing, or deleting, again where the
  last edit of that kind left the caret continues the same step, so a word undoes at once. Every edit goes
  through `BeginEdit`/`EndEdit`; an edit that changed nothing keeps nothing. `SetText` clears the history (a
  value from outside). Page Up/Page Down move a page of lines in a multiline box and to the start or end of a
  single line, repeating while held; Ctrl+Home/End were already there. `MaximumLength` limits typing, Shift+Enter
  and pasting (a paste is cut short), never `SetText`. `MaskCharacter` draws and measures `ShownText` -- the mask
  repeated, index for index with `OriginalText`, so caret, selection and wrapping need nothing else; word rules
  read it too, so a masked box is one word, and it never copies or cuts. `TrailingReservedWidth` keeps a strip at
  the right free of text for a derived box (the number field's spinner).
- **Button**: a tab stop while enabled (`TakesTabFocus`, which the inspector's row and section buttons turn off so
  Tab keeps going field to field); a click still never focuses it. Focused, Enter or Space presses it (`Press`,
  through `Element.RaiseClicked`) and it draws the focus mark. `Label` and `IconElement` no longer take focus, so
  focusing a control lands on the control, not its label.
- **ModalDialog**: `ModalDialogRequest.DefaultButtonIndex`, drawn bold, chosen by Enter. A key goes to the topmost
  menu window first while focus is outside every menu window (`UiInputController.RouteKeyPressesToFocusedElement`),
  so Enter reaches a dialog nothing in has focus yet; a focused text box keeps Enter (it submits).
- **Toggle**: `IsIndeterminate` (`SetIndeterminate`, a bar in the checkbox); a click on it turns it on, `SetIsOn`
  ends it. `ToggleList`'s All is on when every item is, off when none is, indeterminate otherwise.
- **DropdownField**: closed, Space or Enter opens it and Up/Down choose the previous or next option (clamped,
  raising `SelectionChanged`); Down no longer opens it. In any open list Home/End highlight the first or last
  choosable option (`Dropdown.MoveHighlightToEnd`), except under a text box owner, which keeps them for its caret.
  Typing, closed or open, is "Type-ahead".
- **NumericField**: focused, Up/Down step (repeating), Home sets the minimum and End the maximum (with Shift they
  select text); optional spinner buttons (`Configure(..., showsSpinnerButtons: true)`) step from their top and
  bottom halves. A step reads what is typed first, wheel included.
- **Tooltips on keyboard focus**: the element Tab moved focus to shows its `TooltipText` under itself after the
  hover delay, while the pointer rests on nothing with a tooltip of its own (`UiInputController.UpdateElementTooltip`).
- The Controls tab shows each: a limited and a password text box, a number field with spinners, the button's
  tooltip by Tab, ToggleList's indeterminate All, and the dialog's bold Replace.

### Component writes: write scopes and struct updaters (2026-11-03, scopes 2026-11-06)

- **Two forms, one notification.** Every in-place write is versioned and observed, whichever form makes it.
  - **A write scope** (`PackedComponentWrite<T>`, `MultiComponentWrite<T>`, `DirectComponentWrite<T>` in Engine's
    `Stores`): a `ref struct` from `Write(id)` (throws when the entity has none), `TryWrite(id)` (check `.Found`),
    `WriteByDenseIndex(index)`, or a Multi pool's `TryWriteFirst(id, matcher)`. `.Value` is a `ref T`; `Dispose` marks
    the write changed and fires `ComponentChanged` once, after the write, as an updater does. It is always the variable
    of a `using`: the `CAD0001` analyzer (`Cadence/Analyzers`, on `[MustBeDisposedByUsing]`) fails the build otherwise,
    a discarded result or a chained `pool.Write(id).Value.X = 1` included.
  - **A struct updater**: `TryUpdate`/`UpdateByDenseIndex<TUpdater>` with `where TUpdater : unmanaged,
    IComponentUpdater<T>` (`void Update(ref T component)`), and Multi's `TryUpdateFirst(id, matcher, updater)`. No
    delegate overloads and no state tuples.
- **Which one.** An updater stays when it is shared by several call sites (`MovementComponentUpdates`,
  `ShiftCurrentHealthUpdate`, `ShiftCurrentManaUpdate`, `AddQuantityUpdate`, ...), carries logic (a clamp, a check, a
  condition: `TakeHealthUpdate` clamps at 0, `ShiftedHealthUpdate` floors at 1), or is an engine timer helper
  (`Engine.ECS.Systems.ScheduledTimerUpdates`: `SkipOwedPeriodsUpdate<T>`, `SetNextTickUpdate<T>`). A periodic timer's
  re-arm is `timer.AdvanceOnePeriod(period)` on the `ref` either form hands it. A single-site write that only assigns fields is a scope at its call site, with no struct. A
  shared updater sits beside its component (`internal`); the rest are private nested structs in the type that uses them.
- **Matchers.** Multi's operations by match (`TryGetFirst`, `RemoveFirst`, `CountMatching`, `TryUpdateFirst`,
  `TryWriteFirst`) take an `unmanaged` `IComponentMatcher<T>` (`Matches(in T)`), so one matcher picks out an instance
  for every operation; a timer's is `TimerKeyMatcher<T>` by `IKeyedScheduledTimer.TimerKey`. An unconditional "remove
  any one" is `RemoveByDenseIndex(GetFirstDenseIndex(id))`. Writes and updates are called on the pool, where the type
  arguments are inferred: `ComponentManager` has neither (it couldn't infer the component type, and each call paid a
  lookup and a type test).
- **Find-or-add** writes inside the scope and returns when found; the `Add` goes after the block. **No structural
  change to a pool while one of its scopes is open**: in Debug a pool counts its open scopes, and `Add`, every removal,
  `Clear`, `ReserveDenseCapacity` and `Resize` throw while the count isn't zero (a resize would leave the scope writing
  to the old array, a removal would swap another entity into its slot). A Direct pool's `Add` moves nothing and isn't
  guarded. Release checks nothing and pays nothing. The observers `Dispose` fires run after the scope's last use of its
  `ref`, so they may change the pool.
- **No raw mutable `ref`.** There is no public mutable `GetByDenseIndex`, no `IncrementVersion*` and no mutable
  `DirectComponentPool.Get`: each let a caller write without notifying. Only the timer wheels claim and release a
  deadline without notifying, through Engine's `internal` `GetByDenseIndexUnobserved`, because their own
  `ComponentChanged` handler schedules from that pool and a notifying claim would schedule itself again.
- **Scopes are main-thread only.** A scope is a write made now, on the thread running the system. A write recorded on a
  worker and applied later by the main thread in a fixed order would be an updater: a plain value, and `unmanaged`, so
  it holds no pool, bus or reference and its result depends only on the component and its own fields. Nothing records
  one yet (`PLAN-multithreading.md`).
- **Reference-typed fields** (an override definition) are written through a scope; an `unmanaged` updater can't carry
  one. Anything else an updater needs is read before it is built: `HealthDamage` and `ManaCost`/`ManaRestore` resolve
  the effective maximum first.
- **Why the 2026-11-03 "no `ref struct` writer" was reversed.** It gave three reasons. "It can't be stored or queued":
  still true, which is why updaters stay for anything that ever will be. "It holds a `ref` across a resize": the Debug
  structural-change check. "A block can do anything": accepted for an immediate write, since the block is code the
  system could run anyway, and an updater's purity matters only for a write recorded and replayed later.
- **Why, measured.** Field, auto-property and `record struct` writes through a `ref` compile to identical Tier1 machine
  code, so a component's shape costs nothing; the update path does. Over 60k entities, sequential: struct updater about
  1.6 ns per update, a raw `ref` 1.7, the old static-lambda delegate 1.85-1.9; `with` plus a set of the whole struct about
  25% more than an in-place write. Moving 18 single-site updaters onto scopes was neutral in a headless Release A/B
  (2026-11-06, seed 1, frames 600-3600, 5 runs a side, same world fingerprint): `EcsContext.Update` 1.143 -> 1.131
  ms/frame, every system within its own run-to-run spread.
- **Tests** set up state with `pool.TrySet(id, pool.GetReadonly(id) with { ... })` or a scope; only the tests of the
  update path itself define updaters.

### Change observation is declared per pool (2026-11-03)

- **Shape.** `RegisterPackedPool`/`RegisterMultiPool` (and the pool constructors) take a `ComponentChangeObservation`,
  `Unobserved` by default and fixed for the build. `ComponentChanged` and `ComponentRemoving` have guarded `add`
  accessors: subscribing to an unobserved pool throws, naming the component. A pool of an `IScheduledTimer` component is
  always `Observed` (the timer wheels schedule from it), and `RegisterRelationship` registers its link pool `Observed`.
  The game declares three: `AuraSourceComponent` (AuraSystem), `InventoryItemStackComponent` (ToggleItemHolderSync) and
  `StatModifierComponent` (StatModifierExpirySystem), each in the module that registers and observes it. A module (or
  mod) that observes a pool another module owns asks for it in its own `RegisterComponents` with
  `ComponentManager.ObserveChanges<T>()`, before or after the owner registers it, rather than replacing the owner. A Direct
  pool can't be observed (it raises no change events). `EcsBuilder` closes requests once every module has registered its
  components: a later request, or one for a type nobody registered, fails the build. A replacement only has to keep the
  observation its replaced module registered; another module's request applies to whichever module registers the pool.
- **Why per pool, not per write.** Automatic timer scheduling, relationship consistency and lit-item toggles all hold
  only because no writer can skip the notification. Declaring it once per pool keeps that and tells a future scheduler,
  before the build runs, which pools need their changes collected and which can be written in parallel with no
  bookkeeping.
- **Cost.** None per write: the mode is checked only when subscribing; a write still pays the null check on the backing
  delegate it always did.
- **The contract** (on `ComponentChangeObservation`): a change reaches an observer no later than the end of the system that
  made it. Every delivery is still immediate. Checked against today's observers, for when writes move to workers:
  - Every observer reads the written component by the dense index it is handed, and a dense index is only valid until
    the next removal from that pool. A deferred change list has to carry the written value (or a stable instance key),
    not `(entityId, denseIndex)`.
  - `Relationship` needs immediate delivery: it checks a link when it is written (a refused one is removed and throws),
    and `TryGetTargetEntityId` reads the target side it keeps. Link pools stay main-thread only.
  - `ToggleItemHolderSync` needs immediate delivery as written: `ComponentRemoving` reads the stack before it goes,
    `SwitchOff` passes which toggle it is ending through a field set around the write, and the `IsDestroying` check
    reads the moment of delivery.
  - The timer wheels, `StatModifierExpirySystem` and `AuraSystem` fit, once the value travels with the change.

### Component shape (2026-11-03)

- **Shape doesn't cost; choose it for what it allows.** Field, auto-property and `record struct` writes through a `ref`
  compile to identical Tier1 machine code (see "Component writes: write scopes and struct updaters").
- **Mutable components use auto-properties**, which the interfaces they implement (`IScheduledTimer`,
  `IRelationshipLink`, `IHotkeySlotBinding`) need anyway. A public field only where a member must be passed by `ref` or
  a nested struct changed in place; no component has one today.
- **`readonly` struct or record only for a component never changed after it is added** (markers, snapshots, spawn
  records). Replacing a whole struct (`with` plus a set) costs about 25% more per write than changing it in place, so a
  component written on a hot path is mutable: `DamageContributionComponent` went from a `readonly record struct`
  rewritten with `with` on every hit to a struct whose `TotalDamageDealt` the ledger adds to in place.
  `ProcessingTierComponent` (on a tier change) and `SpawnRecordComponent` (its crawler flag, once) are rewritten whole,
  and stay readonly: both are a few bytes, so a whole write costs what an in-place one does.
- **Any non-auto member of a mutable component is `readonly`**, so reading it through `ref readonly` (every
  `GetReadonly`) never copies the struct. Auto-property getters are readonly already.
- **The other conventions this pass settled:** a `*State` class is a bag of public fields for one or two collaborators
  (`ElementGeometryState`'s doc comment, with `PointerState`'s single-writer exception), and UIEngine's options bags
  (`ElementOptions` and its parts) are `init`-only.
- **Every component is described** (2026-11-18, "Component property tables" below): `[DescribedComponent]` on a
  `partial` struct. A get-only member that names the instance (a Multi pool's timer or instance key, what the pool holds
  one of per entity) stays `{ get; }`; any other value a constructor sets is `{ get; init; }`, so a table can write it
  through `with`. A settable member something else is indexed by or rebuilt from (a keyed timer's key, an aura source,
  `TransformComponent`, the tier, the spawn record) is `[ReadOnlyProperty]`. Private state is read by a described
  property or marked `[NotAProperty]` (a timer wheel's mark needs neither).

### Component property tables (2026-11-18)

`PLAN-generated-component-property-access.md`. One description per component for inspection, editing, saves and
diagnostics, generated at build time; nothing on the frame reads it.

- **What a table is.** `Engine.ECS.Properties`: a `ComponentPropertyTable` of ordered `ComponentPropertyDescriptor`s
  (stable name, `ComponentPropertyKind`, `ComponentPropertyMeaning`, flags `ReadOnly`/`NotSaved`/`NotShown`/`Optional`/
  `Derived`, a nested type's table or an indexed one's row) and a traversal: `ComponentPropertyAccess<T>.Read(in T,
  ComponentPropertyVisitor)` -- one call per property, integers as `long` and numbers as `double`, no boxing, no
  strings -- and `Write(ref T, path, in ComponentPropertyValue)`, which refuses (returns false, nothing written) a
  read-only member, a value out of its type's range, an undeclared enum or flag value, or a path that names no value.
  A path is the property index, then one index per nested or indexed level.
- **The generator** (`Cadence/Analyzers/ComponentProperties`, `ComponentPropertyTableGenerator`) emits a nested
  `PropertyAccess` inside every `[DescribedComponent]` or `[DescribedValue]` partial struct and one module initializer
  per assembly filling `ComponentPropertyAccessOf<T>.Access` for each component (a mod's assembly registers itself when
  `ModuleLoader` first constructs one of its modules; the slot doesn't keep a collectible context alive). Members: every
  public instance property and field, plus private ones marked `[ComponentProperty]`, less `[NotAProperty]`. Settable by
  a public setter (assigned) or `init` (written through `with`); get-only is read-only; a get-only property with no
  backing field is `Derived` (read-only, not saved). `CAD0002`: a member whose type is none of the kinds, a described
  struct, a `[DescribedByHand]` struct or a `[DescribedDefinition]` class -- or private state no described property
  reads. `CAD0003`: not partial, nested in a non-partial type, or generic.
- **Kinds.** Integer, Number, Boolean, Text, Enum, Flags, Guid, Color (FNA's, by name), Tag and TagQuery (by name;
  a query is read-only until it has a written form), Nested, Definition (a shared reference shown as a summary, never
  written), Indexed (hand-written only); `EntityKey` is an Integer with the meaning `EntityKey`; `Nullable<T>` and a
  nullable reference are the inner kind with `Optional` (read as `Absent`, cleared by writing `Absent`).
- **By hand** (`[DescribedByHand(typeof(...))]`, the access in `Game/ComponentProperties`): `BodyPartStateComponent`
  and `AbilityScoresComponent` (inline arrays read through methods, rows named by a meaning), `ActionSource` (packed;
  read-only; its identity as name and crawler number). `RelatedSourceComponent<TLink>` is generic, so
  `ComponentManager.RegisterRelationship` registers its table.
- **Meanings** name what a value stands for: the engine's in `ComponentPropertyMeaningNames` (Frame, Frames,
  EntityKey, EntityId, MapPosition, Tiles, BehaviorId), the game's in `Game.GamePropertyMeanings`. Resolving them
  (display, choices, persistent form) is Phase 2's.
- **Pools** implement `IDescribedComponentPool`: `PropertyTable`, `ReadProperties(entity, visitor)` (each instance
  between `BeginInstance`/`EndInstance`, with its version), `ReadInstanceProperties(entity, instance, visitor)` (one
  instance: what inspection and edits read, so a Multi pool's block never reads its siblings) and
  `WriteProperty(entity, instance, path, value)`, which
  writes a copy through the table and stores it through a write scope only if the table took it -- one version and one
  observation per write, none for a refusal.
- **Never gameplay.** A raw write raises no event and follows no rule. `ComponentPropertyArchitectureTests` fails Game
  code outside `ComponentProperties`, `Admin`, `Views` and `Diagnostics` that names a runtime type of the namespace (the
  attributes are fine anywhere), and any built-in pool with no table.
- **Inspection** (Phase 2, 2026-11-18): `GameViews.ComponentInspection` (`ComponentInspectionView`) lists an entity's
  instances sorted by component name with their versions (`CopyInstances`: a traversal that formats nothing) and
  formats one instance's rows on demand (`CopyRows`): each value through its meaning's resolver
  (`ComponentPropertyMeanings`: the engine's Frame and Frames; the game's in `GameComponentPropertyMeanings` -- keys and
  ids as names, body part rows named by the race and only its parts shown), an `ActionSource` as one row, and
  `SimpleHealthComponent`/`BodyPartStateComponent` with their modified maximum as derived rows. `InspectionWindowContent`
  keeps one block per instance and rewrites one only when its version changed, or every refresh if it shows a frame in
  seconds or a derived row; a component added or removed rebuilds the view. An unsimulated creature's defaults are
  `CopyUnsimulatedDefaults`, which rebuilds the record in a staging world. Body part state is added only once something
  happens to a part, so an untouched creature lists no `BodyPartStateComponent` (the subject block's bar still shows
  its health). Components have no `ToString`: a test comparing two entities reads `Tests/GameTests/ComponentProperties/ComponentSnapshots`.
- **Editing** (Phase 3, 2026-11-18): `AdminTools.ComponentPropertyEdits` (`ComponentPropertyEdits`) writes one value by
  entity key through the pool's table write and keeps the edit for revert; a keyed timer is named by its key, anything
  else by position and refused if the entity's count of that component changed. Destroyed is refused, dead is not; a
  relationship's links are checked before they are stored (`PackedComponentPool.PropertyWriteCheck`), so a refused link
  is never written. A revert restores the value, not the world. `ComponentPropertyFields` (UIEngine) maps a descriptor
  onto a `FieldRow` -- the same rows the Workshop's content inspector uses -- with a meaning's choices as a searchable
  choice. The inspection window edits only in Edit mode (its "Edit" title button, for an entity inspected in Admin
  Mode), which holds the game paused (`MapViewState.IsEditingComponents`, part of `MapWindow.IsPaused`), so nothing
  changes under a focused field and the view isn't rebuilt by a component coming or going; it ends with the Admin
  inspection or a minimize; the button is on the title bar only while Admin Mode is on. A search box above the view
  filters the component blocks by name. What a component caches from others is recomputed after an edit or revert
  through `ComponentPropertyEdits.RefreshAfterWrite<T>` (Admin's: `ComponentPropertyEditCaches` -- an ability score's
  total, the only stored derived stat); a new cached value registers there. The map's Admin menu has "Revert last edit":
  the latest edit of an entity that still exists (`ComponentPropertyEdits.Latest`, which forgets destroyed entities'
  edits, as `Revert` does), disabled with the reason `RevertRefusal` gives. An editable block holds the instance it was
  built for (`EditableBlock.Target`, moved on by each edit through `CurrentTargetOf`): a commit names that instance, and
  a refresh that finds another instance at its position rebuilds the view. A title button that comes and goes stays
  attached and is hidden (`Window.SetTitleButtonShown`), so it closes with its window; `Element.AddChild` on an element
  that can't hold children returns the child to its pool rather than dropping it.
- **Snapshots** (Phase 4, 2026-11-18; the plan's decisions 16-19): `EntitySnapshots` (Engine.ECS.Properties) captures a
  set of entities' described components as JSON and restores them onto fresh entities through each pool's `Restore`
  (built from saved leaves by `ComponentPropertyAccess.Restore`, then `Add`, so timers schedule and observers hear of
  it).
  - **Restorable:** every saved member can be restored: a get-only auto-property that is saved fails `CAD0002`, so a
    member that names its instance is `{ get; init; }` with `[ReadOnlyProperty]`.
  - **How values are saved:** a value is saved by its meaning's persistent form (`ComponentPropertyPersistence`):
    - frames relative to the capture;
    - entity keys as positions in the snapshot;
    - a counter's values (stack ids, toggle keys) as ordinals, issued fresh on restore;
    - session ids by the Guid or key they stand for.
  - **Definitions** go through their content codecs, and anything else is saved as itself (`EntitySnapshotValues`).
  - **Order and placement:** links restore after everything else, so their targets exist. The game's host
    (`GameEntitySnapshots`) creates each entity tiered, places it as a spawn is, and recomputes its ability score
    totals.
  - **Adding a meaning:** a new meaning a saved member uses registers its persistent form there, or the snapshot check
    (`GameEntitySnapshots.Check`, held empty by `EntitySnapshotTests`) names it.
  - **Not captured:** a skeleton, whose spawn record rebuilds it.
  - Nothing in the game calls it yet: it is the per-pool half of "Data storage" and "Save and load Beyond
    neighborhoods".
- **Cost** (Phase 0, Release): reading every property of a component through the traversal is about 33 ns and
  allocates nothing; formatting rows through it about 350-410 ns, against `ToString`'s 580-680 ns and 371 bytes and
  cached reflection's 770-815 ns.

### Map layers: moving between them and sensing them (2026-12-23)

`PLAN-map-layer-interaction.md` holds the decisions and the research behind them. The sections after this one cover reaching
another layer, falling, and the three looks.

- **Everything stays on its own layer by default:** aiming, containers and corpses (`ContainerAccess`), paths and auras
  (`AuraLayerTests`). The exceptions are an action's `CrossLayers`, what falls from the air, and light, which Ground and Flying
  share because they share one sight.
- **The Local tier covers every layer** within its radius, so a flyer trading shots with the player acts at full speed.
- **Changing layer is an effect, `LayerChange`,** through the build's one `EntityTeleporter` (`EffectServices.Teleporter`),
  so tiers, auras, terrain contact, a walk and an attack all see an ordinary teleport. It is asked first like a cost: no
  layer that way is `NoLayerThere`, a footprint that doesn't fit is `NoRoomThere`, and nothing is spent.
- **One rule for sensing, `LayerSenses`.** `SenseBetween` names the sense joining two layers; `Senses` asks it for a pair of
  entities, by range between footprints. Ground and Flying share one sight, so Sky Sense also asks `IEntitySight`.
  Outside Game it is read through `LayerSenseView`.
- **Sensed isn't seen.** `PlayerSight` knows nothing of senses, so drops still act only on the player's own layer, and
  Target mode asks `LayerSenses` for a creature on another (next section). `PlayerMapSight` is what lets a sensed layer be
  drawn and inspected, and its `Version` counts the player's position and senses, since what it shows of another layer
  follows both.
- **Viewing another layer** is only looking. `MapWindow.DecideClick` answers `OnAnotherLayer` for anything but Inspect, and
  `ActionTargetingController.ArmedLayerRefusal` refuses an armed click there unless what is armed reaches it. From its
  hotbar slot, an armed use that covers only the user, or that isn't aimed, still works.
- **Flying has no floor of its own,** so its view reads Ground's cells: floors, black where a wall stands, and one dark wash
  over the whole view (one quad, so no seams between tiles). No walls are planned there: `AreaContentValidation` refuses one on Flying.
- **A toggle that places nothing on a tile is never armed** (`ToggleArming.PlacesOnTile`): a sense turns on at one press in
  Ground mode too, where the Lantern is still aimed first.

**Measured** (Release, seed 1, every phase together against the build before the first). Headless A/B, frames 600-3600: standing
2.923 to 3.016 ms a frame, +3.2% against a 17.7% spread; with `--benchmark-player-walk` 2.825 to 2.929, +3.7% against 4.5%.
Nothing flagged. The builds played different worlds, since creatures on every layer near the player now act at full speed and
Fairies shoot down. Windowed, frames 600-2100, two runs a side, `Shell.Draw` ms/frame: before 0.657 and 0.701, after 0.722 and
0.685, so no difference beyond the noise with no sense on. CPU time only.

### Reaching another layer (2026-12-23)

**An action lands on another layer only when it reaches there and its user senses it** (`PLAN-map-layer-interaction.md`,
Decision 5). Magic Missile joins Ground and Flying; Earth Missile, a test copy the player starts with, Ground and Underground.

- **Reach is content:** `TargetingSpec.CrossLayers` (`"cl"`), the set of layers a spec joins, none by default. A build refuses
  one that names a single layer, a melee action's, and one laid out around its caster (`TargetingContentValidation`).
- **One answer, `TargetResolution.LayerAimRefusalOf`** (`OutOfReach`, `NotSensed`), read by aiming, NPCs, the walk into range
  and the use itself (`IActivationUse.IsAimedInReachOfLayer`, asked before cooldown, lock and cost).
- **The aimed tile's layer decides the rest.** `Resolve` treats the caster as standing at the same X and Y there: same range, no
  cost for height, and only creatures on that layer are met. Walls on either layer stop it (`AimWalls`, over Engine's
  `MergedLayerSightBlockers`). `Resolve` asks reach but not the sense, so losing the sense mid-windup doesn't void a shot;
  a marked creature that goes where the shot can't reach is lost, and it lands on the aimed tile.
- **Straight up or down is a path one tile long** (`TargetPathRequest.IsFromAnotherLayer`). On one layer an aim at the caster's
  own footprint has no direction and meets nobody, which left whoever was overhead untouched.
- **Marking another layer's creature takes sensing it** (`LayerSenses.Senses`), where one on the same layer takes seeing it.
- **A walk into range stays on the walker's layer** (`PathGoal.AimingAt`'s `walkerLayer`), so its destination and its aimed tile
  may differ in layer.
- **The player's own windup is drawn on whichever layer is shown,** since the map returns to theirs as it starts. Anyone else's
  is drawn only on the layer it lands on.
- **Measured** (headless Release A/B, seed 1, frames 600-3600): all systems 2.801 to 2.849 ms a frame, +1.7% against a 2.4%
  spread, nothing flagged. The two builds played different worlds, as expected: Fairies can now attack from the air.

### Falling from the air (2026-12-23)

**Flying has no floor, so what is let go of there comes down on Ground** (`PLAN-map-layer-interaction.md`, Decision 7).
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

### Churned ground (2026-12-23)

**With Earth Sense, the floor over something living Underground is broken up and moving, and that is all the player is
told: something is there, and how big** (`PLAN-map-layer-interaction.md`, Phase 3).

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

### Tremorsense (2026-12-23)

**From Underground with Earth Sense, each living creature on Ground sends out rings, through walls and darkness: something
is there, and how big** (`PLAN-map-layer-interaction.md`, Phase 4).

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

### Bird's-eye view (2026-12-23)

**From Flying with Sky Sense, each living creature on a Ground tile the player sees is drawn below, small and blurred: what
is there can be guessed, never read** (`PLAN-map-layer-interaction.md`, Phase 5).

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

### Aura look: areas coloured by meaning, and light past the aura (2026-12-24)

**An area on the ground is edged in the colour of what to do about it, whether it is an aura or an enemy's attack, and light is
only lighting** (`PLAN-aura-look.md`, Decisions 1-9, with the references, the other games and what each phase built).

- **Four meanings** (`AreaPalette`). Each has a second sign, so colour is never the only one:

  | Meaning | Colour | Second sign | Used by |
  |---|---|---|---|
  | Harmful | Orange | Solid edge, a ring moving outward | Harmful auras, attacks that can be dodged |
  | Harmful, can't be dodged | Magenta | Diagonal hatching | Enemy attacks only: any aura is left by walking |
  | Beneficial | Cyan | Dashed edge, a ring moving inward | Healing Shrine, Holy Ground |
  | Not for you | Pale grey | A thin line, nothing else | Any aura you carry yourself, Dread |

- **Why these colours.** Differences (CIE76) under simulated colour blindness; under about 20 is easily confused. Orange beside
  red falls to 16 for a deutan player and beside green to 16 for a protan one, so neither red nor green is used. The worst pairs
  kept are orange/magenta 30 (tritan), magenta/cyan 39 (protan) and orange/cyan 100 (protan).
- **Game decides the meaning, Presentation the colour.** Each entry states `IEffectEntry.Bearing`; any harmful entry makes an
  aura harmful (`EffectBearings`). `AuraView.BearingOnPlayer` is null for an aura with no effects, which gets no edge, and
  Neutral, "not for you", when nothing it does can touch the player. A source the player carries is Neutral too
  (`PulseSourceReach.CarrierId`), since a source leaves its carrier alone; another's source of the same aura is still harmful.
- **Taken from FFXIV:** a still boundary, a thin line with a gradient fading inward, a nearly clear middle, one ring a second,
  the theme in the fill, and drawn on the floor under everything.
- **An area never colours what is in it** (2026-12-25). Creatures, corpses, items and fixtures are drawn over the area in their own
  colours, taking only the light (`SpriteGlow.LightOnlyAtGroundPoint`, as walls do). They used to be blended with the glow of the
  tile they stand on, which hid an item lying in a healing shrine's area.
- **Left out:** smooth circles (a half-covered tile would look safe), an outline per aura (areas of one meaning share theirs, so
  a lava lake is edged only at its shore), and textured fills (the fill is the aura's own glow).
- **The secondary option wasn't needed:** the soft bleed with a highlight line, had this look read badly.
- **Drawing.** One quad over the floor after the ground image, before ground marks, walls and creatures. `MapAreaTexels` packs each
  tile's meaning and its depth from the edge, and the shader's `AreaIndicator` mode draws line, gradient and ring from it, at a
  constant width in screen pixels. Only tiles the player sees, and no line against a wall. `MapTelegraphTexels` does the same for
  windups through the shared `MapAreaDepths`; the telegraph keeps its rising charge fill.
- **Light** fades by `(1 - (d/r)²)² / (1 + 0.05·d²)` of its power (`LightFalloff`), `d` in straight-line distance and `r` the source's
  size plus the aura's `LightExtension` (`"lx"`, 3 by default). So it is round, passes the aura's edge, and is exactly 0 at `r`. The
  aura's `Falloff` and size stay its effects' alone. An extension of 2 was tried and dropped: Crawler's Light would have been seen
  3 tiles instead of 4. `LightField` counts in 1/32 of a power, whole numbers, so a light taken out leaves exactly what was there.
- **A lake of lights skips its sweeps.** From 64 standing lights, `LightField` counts the walls around the view once
  (`SightBlockerCounts`), and a light with none in its square sees all of it without a line-of-sight sweep. The light is the same
  (`ALakeOfLava_BesideWalls_LightsEachTile_AsEveryLavaTileItSeesWould`).

**Measured** (Release, seed 1, against the commit before; the headless runs simulated the same worlds). Milliseconds a frame:

| | Before | After |
|---|---|---|
| Whole simulation, player walking (headless, 3 runs a side) | 1.15 | 1.19 |
| `SightSystem` in that run | 0.011 | 0.015 |
| Whole simulation, aura stress at 100%, player walking | 6.45 | 6.47 |
| `SightSystem` in that run | 0.185 | 0.229 |
| `SightSystem`'s worst frame, walking through a lake of lava | 11.8-12.9 | 6.6-7.7 |
| Graphics card, a lake of lava in view, 24 px tiles (3 runs a side) | 1.8-2.3 | 1.6-2.1 |
| `Draw.MapWindow` (processor), the same runs | 0.28-0.30 | 0.37-0.54 |
| Graphics card, the same at 64 px tiles (one run a side) | 2.3 | 2.0 |

- **Every windowed run held 60 fps.** The 0.54 is from a run where the whole simulation was slow too; the other two are 0.37 and 0.38.
- **The graphics card's time** is Windows' per-process "GPU Engine" running time over 12 s, on an RTX 5060 at under a third of its
  full clock. It varies more between runs of one build than between the builds, so it shows only that the difference is small.
- **A game's first frames** lay out all the light on code not yet optimised: about 15 ms at worst in `SightSystem`, against 12-13
  before.

### Test isolation

`PLAN-unit-test-structure.md` holds the review, the baselines and the phases.

- **Tests have content of their own.** The shipped tables are retuned, renamed and deleted freely, so no test expects a value
  of them. Both suites read the test master (`Tests.Support/TestMaster`, through `TestMaster`): a copy of each table, its
  sprites and sheets cut to the ones code, content and tests name. Its values change only with a test. It is a copy, not
  the shipped files, because expectations worked out from live content still break when a record changes shape or goes.
- **Shipped content is checked, never expected.** `ShippedContentTests` and the few files `ShippedContentArchitectureTests`
  lists read it through `ShippedMaster`: it builds, is written canonically and in Guid order, its sprites load, and it
  holds every record the game's code names by constant. Deleting one of those fails; deleting any other record doesn't.
- **Three kinds of test.** Isolated (the default, in parallel), shared read-only, and serial (`[DoNotParallelize]`). A
  shared fixture is never written, and a catalog read that caches counts as a write: `ActionCatalog.GetOrCreateDerived`
  writes an unlocked dictionary, so `BlueprintTestContext` keeps one built session per test thread.
- **`CAD0004` (`SerialTestResourceAnalyzer`).** Runs only in a compilation that can see `TestSupport`'s attribute. It
  follows what each member names, lambdas and field initializers included, and counts a test class's constructors,
  `TestInitialize` and `TestCleanup` as part of every test. The error gives the path to the resource. It doesn't follow
  a virtual or interface call to its implementations, or a call into another assembly: following them would flag every
  test that calls `Dispose`.
- **Allowances are exact counts** (`TestIsolationArchitectureTests`), so a new use in an allowed file fails, and so does
  a listed use that has gone.
- **A blocking wait on a dedicated thread must not depend on the thread pool.** `DiagnosticsLink` waited on
  `ConnectAsync(...).Wait(5 s)`; with the pool busy the completion arrived late and it closed a connection that had
  already been accepted. Its sender thread now connects synchronously.
- **A test that waits is `async`** (`TestWait.UntilAsync`), so it holds no pool thread while what it waits for needs
  one, and neither suite raises the pool's minimum. A per-thread measurement (`GC.GetAllocatedBytesForCurrentThread`)
  stays between two awaits, because a continuation can resume on another thread.
- **A test of concurrent access forces the overlap.** Dedicated threads released together from a `Barrier`, never
  `Parallel.For`, which may run the body one at a time and pass without the race ever happening
  (`ARecordDecodedFromManyThreadsAtOnce_IsOneInstance`).
- **Determinism checks** (`Tests/Determinism`) run a mixed NPC scenario through the real system, with each behavior
  wrapped by Guid to record it. `SimulationTrace` holds entity keys and definition Guids only, because ids, handles and
  stack counters differ between sessions in one process. They hold that a seed decides the trace, that each creature
  chooses the same in either order, and that choosing moves no component version or random stream. They run on one
  thread, so they don't show that choosing is safe to run concurrently: `NpcDecisionServices.BlueprintActions` can still
  write a cache and a derived action on first ask.
