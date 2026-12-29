# Pathfinding and click-to-move (2026-12-18)

Part 3 of the isometric overhaul: the player moves by the mouse, along a path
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
  click). Which button is which is the player's ("The map's mouse buttons"); below, a press or click is the Move button's:
  - **A press** walks:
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
    cast at its maximum range toward the target, a swing at the air (`standsInPlace` on `TrySelectActivationTarget`); the
    hover preview shows the same while Shift is held (`PointerState.HeldModifiers`, published by `UiInputController`). The
    player's Walk Into Range setting, off, does this without Shift: `ActionTargetingController.StandsInPlace` is the one
    answer the click, a drop, a shop trade and the preview read. A re-press of the slot reads the setting alone
    (`WalksIntoRange`), since Shift may be part of the slot's key. The walk carries what was armed (`ArmedActivation`, on `ArmedWalk`)
    and disarms it, so arming something else on the way only shows its reach and shape: the walk goes on, and on
    arrival uses what it set out to use (`ActionTargetingController.TryActivateAtTile`), leaving the new arm armed.
    Confirming the new arm replaces the walk, by a walk of its own or by being used. Escape and a click of the cancel button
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
  - **The word at the cursor** says what a click of the Move button would do when that is more than walking:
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
  - **The camera** always follows the player outside Admin Mode (see "Steps slide and the camera follows"). Panning and Home exist only in Admin
    Mode, and switching it off homes the camera on the player.
- **Drawn** (Phase 8, 2026-12-18). The path still ahead is a red line on the ground, not a tile wash, so it never
  competes with the targeting, telegraph and container washes on the same tiles:
  - The line runs from the centre of the player's footprint through the centre of the footprint at each step.
  - An outline marks the footprint the walk ends on.
  - Both are ground marks (`MapGroundMark.Line`/`Outline`), drawn by `MapRenderer` (`MapGroundLines`: thin rotated
    rectangles at `TileToScreen` positions, so they follow any projection) after the ground and before what stands
    on it.
  - A segment with an end on an unexplored tile, and the outline around an unexplored end, are drawn at half strength:
    the path there is a guess, planned as if the dark were open, so the line never breaks off and jumps.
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
