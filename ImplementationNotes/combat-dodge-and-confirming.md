# Combat Overhaul: Dodge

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
- `Engine/Math/TargetShape` is now `[Flags]` (`AdjacentWithSelf` retired -> `Adjacent | Self`, see
  "Actions/Effect framework, Scrolls, Wands") and `TargetingSpec` gained `Metric: DistanceMetric` (Manhattan/Chebyshev,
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
- **A dodge goes on its key, never armed** (2026-12-18, replacing
  arm-then-confirm): the press steps the footprint one tile toward the held WASD keys (combined: W and D is a diagonal;
  opposite keys cancel), else toward the tile under the pointer (`ActionTargetingController.TryDodgeAtOnce`, the pointer
  tile recorded whatever is armed). With no key held and the pointer over a window, not the map -- the Dodge slot
  clicked, or its Actions window double-click -- it dodges where the player stands, as it does held in place. The pointer
  over the player's own footprint, or a dodge with no way open, dodges in place and says "Can't dodge that way" at the
  cursor (`ActivationRefusalCursorText`). The keys it
  stepped along are claimed that frame (`ClaimKeysOfThisFramesDodge`, `MapWindow._claimedKeysThisFrame`) so a fresh
  press of one isn't also a move that replaces it. The Actions window's double-click does the same.
- **A blocked dodge turns one direction to either side, never further** (2026-12-23): aimed south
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
  aimed at, except that a wall stands for the floor beside it (next bullet). What never marks its user
  (`TargetingSpec.NeverMarksUser`, content `"nu"`, 2026-12-26) treats the player's own tile as one without them, so
  hovering yourself with an attack takes the target near the cursor, or nothing. Every attack offering Target mode
  sets it; Grow, Shrink, Torch and Ring of Lava are for the caster too, and Toxic Flask and Volatile Concoction stay
  drinkable by choice. `IsAimable` doesn't read it: it knows no mode, and would refuse Ground mode at your own feet. Nothing to land on, or a
  refused confirm, leaves it armed with nothing paid. "Off the map" includes over another window: the
  map reads a hovered tile only while `PointerState.IsOver` it (`PointerState.HoveredElement`, the
  element the input handlers were handed that frame), so a hotbar click isn't aimed at the tile under
  the hotbar.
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
