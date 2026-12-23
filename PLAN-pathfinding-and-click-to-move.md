# Pathfinding and click-to-move

Plans part 3 of the isometric overhaul:
- **The player moves by the mouse.** A click walks the crawler to that tile along a path. Holding the button keeps
  walking toward the cursor, re-pathing as it moves, as in Diablo II and Path of Exile. An armed action confirmed
  out of range walks just close enough to use it.
- **A path is the step rule, repeated.** Every step on a path is one `MovementCandidates.CanStep` already allows, for
  a footprint of any size. A path can't promise a step the game will refuse.
- **Clicks mean one thing each.** A plain click walks, or walks to something and uses it. Modifiers do the rest.
  The right-click menu stays, and every gesture calls what its menu option calls.
- **The camera stays on the player.** Right-drag panning goes.
- **The search is Engine tile math** (`Engine.Tiles`), the rules it searches by are Game's, and NPCs can share it
  later.

The other parts, for context: 1 the projection seam (built 2026-12-15), 2 field of view and darkness (built
2026-12-16), 4 the isometric projection with the Stone Crypt test tiles.

Written 2026-12-16 from a read of the code, TODO.md's "Grid pathfinding and navigation" entry, and a survey of
movement bindings in Diablo II, III and IV, Path of Exile 1 and 2, Grim Dawn, Torchlight II and Last Epoch (sources
at the end).

**Status:** written 2026-12-16; questions answered 2026-12-17 (see the end) and folded into Decisions 4, 8, 10, 11,
12, 13 and 14. Phases 0-8 built (0-4 on 2026-12-17, 5-8 on 2026-12-18; Phases 3-6 checked; Phase 8 checked 2026-12-22). **Part 3 is complete.**

## What the code says today

### 1. Already in place

- **One step rule.** `MovementCandidates.CanStep` is the rule every step is taken, written and offered by: one of the
  eight tiles around, on the same layer, occupiable by the whole footprint (`CanOccupy`: structure or floor blocks
  everyone but Phasing, a Blocking occupant blocks Blocking movers), and a diagonal only when one flank is open
  (`IsDiagonalMoveClear`). Off the map, unloaded neighborhoods included, is never occupiable.
- **A diagonal costs √2.** `MovementSystem` locks a diagonal step for `DiagonalActionLockMultiplier` (1.414) times a
  cardinal one, so the octile distance is exactly how long a walk takes.
- **The player is moved every frame** (`MovementSystem.BeginFrame`), one step at a time, written as
  `MovementComponent.NextMapPosition` and taken once the action lock clears.
- **`MovementComponent.TargetMapPosition`** ("the position the entity is pathing toward") exists and nothing sets it.
- **One writer of the player's turn.** `PlayerCommands` holds a single buffered command (newest wins, 0.25 s expiry),
  writes through `IntentWriter` (an activation clears the step, a step withdraws pending activations), and every
  frame `Flush(heldDirection)` writes the held WASD direction once the lock clears.
- **WASD names screen directions** (`PlayerMovementController`, `ScreenDirection`), which the projection turns into
  grid steps, so part 4's isometric view keeps them right.
- **No movement during a windup.** The windup holds the lock; only Dodge cancels it.
- **The map window's mouse today** (`MapWindow`):
  - left click (on release): confirms the armed action, item or drop if anything is armed, otherwise selects the tile
    for Basic inspection;
  - left double-click on the tile just selected: opens the container there (`TryOpenContainer`, the "Loot"/"Shop"
    option's path);
  - right tap: cancels (disarm, then the buffer, then the windup), otherwise opens the tile's stacked menu ("Loot",
    "Shop", "Take All", "Inspect", Admin's "Spawn here >"/"Apply >");
  - right drag: pans the camera and stops it following the player until Home;
  - Left Alt: Target/Ground mode (`TargetingModeSwitch`); Space pauses; Page Up/Down change the shown layer.
- **Clicks carry their modifiers** (`Element.HandleClick(position, KeyModifiers)`, `InputModifiers`), captured at the
  press.
- **Dodge** is bound to F by default (the DefaultAttack slot), and rebinds like any action. Pressing its key arms
  it; a click or a W/A/S/D press confirms a one-tile step of the whole footprint toward that side
  (`DodgeFootprint.StepDirection`/`SideTile`). Its cooldown is the action lock.
- **The pointer picks through the projection** (`TileMapCamera`, `MapPointerHit`) and only names what the player sees.
- **The player's sight knows what was explored** (`SightView.IsSeen`/`IsExplored`, Part 2), and walls bump
  `World.SightVersion`.

### 2. What is missing

| Found | Consequence |
|---|---|
| No path search anywhere | An A* over the grid in `Engine.Tiles`, allocation-free and bounded (Decisions 1-2) |
| `CanStep` checks one step; a 3x3 player needs a path its whole footprint fits | The search's edges are `CanStep` itself, and a clicked tile becomes a set of footprint goals (Decision 3) |
| Nothing holds a destination | The player's destination in Game, followed by `PlayerCommands` (Decision 6) |
| Left click selects for inspection | Click walks; inspection moves to a modifier and the menu (Decision 9) |
| Double-click opens a container only after a select | A click on a container walks there and opens it; the menu option does the same (Decision 10) |
| Right drag pans and detaches the camera | The camera is bound to the player (Decision 13) |
| Dodge arms first, then needs a click or key | A dodge's key goes at once toward the cursor (Decision 12) |
| An armed action confirmed out of range does nothing | It walks into range, then confirms (Decision 10) |
| Clicks fire on release; nothing reports a held button over the map | A press and a held pointer reach the map window (Decision 7) |
| NPCs never path: Engage and Flee step one tile and stick on walls | They can use the same search later; part 3 wires only the player (Decision 15) |

## What similar games do

- **Hold to move is universal.** Diablo I and II, Diablo III and IV, Path of Exile, Grim Dawn, Torchlight II and Last
  Epoch all move on the left button: a press walks to the cursor, and while it is held the destination follows the
  cursor, every frame. Releasing finishes the walk to the last point (Diablo) or stops. Diablo I's own guide says the
  character follows the cursor while the button is held, until it is released or no path is available.
- **Left click on a creature attacks; on an object, interacts.** The left button is "Move / Primary Skill /
  Interact" in Diablo III, Grim Dawn and Last Epoch: over a monster it uses the primary skill (walking into range
  first), over a chest, NPC or item it walks there and uses it, over floor it walks. There is no separate select
  gesture: hovering shows the target's name and health at the top of the screen, which is the "inspection".
- **Shift is "stand still"** in Diablo III and IV (Force Stand Still / Hold Position), Grim Dawn (Stationary
  Attack), Last Epoch and Torchlight: the click attacks where the cursor is without moving. **"Move only" / Force
  Move** is its opposite: walk there, ignoring what's under the cursor. Diablo III ships it unbound and players bind
  it to a mouse button; Path of Exile lets the left button be "Move Only". Players complain most where these blur
  (Diablo IV's hold position still walking, Last Epoch's move key casting).
- **Alt shows item labels** on the ground (Diablo II, III, Torchlight, Path of Exile).
- **Ctrl and double-click** carry no movement meaning in any of them; Ctrl+click is commonly item transfer in
  inventories.
- **Dodge goes toward the cursor at once.** Diablo IV's Evade and Path of Exile 2's dodge roll are one key (Space):
  with click-to-move they roll toward the cursor; with WASD held, toward the held direction (Diablo IV offers
  either as an option, and reports of it rolling the wrong way are the most common complaint). Neither arms first.
- **WASD sits beside the mouse** in Diablo IV, Path of Exile 2 and Last Epoch (Season 2), as a setting, with the
  mouse still aiming.
- **Unreachable clicks** walk to the nearest point that can be reached, the usual answer in engines' own tools
  (Godot's `allow_partial_path`, Unreal's partial paths), and what players of all these games expect from a click
  on a wall or a ledge.

What this game has that they don't: an arm-and-confirm hotbar, a Target/Ground mode on Left Alt, tile-precise
telegraphs, a right-click menu that drives every non-default action, Admin Mode's inspection, and footprints up to
3x3 for the player. Those shape the decisions below.

## Decisions

### Decision 1: the search is A* over the grid, in Engine.Tiles

- **`Engine.Tiles.GridPathSearch`**: A* with the octile heuristic (cardinal 1, diagonal √2, so it matches the lock),
  a binary heap, and node arrays reused across searches (cleared by generation stamp, never reallocated once large
  enough), so a warm search allocates nothing.
- **Generic over a struct rules type** (`IGridPathRules`: may this step be taken, what does entering this tile
  cost, is this a goal, and the cheapest cost any tile can have), as `ISightBlockers` is for sight, so the engine
  knows nothing of walls, creatures, terrain or auras.
- **Costs are multipliers on a step's length, always above zero.** A tile may cost less than neutral (Decision 4),
  so the heuristic is the octile distance times the rules' cheapest multiplier, which keeps A* exact.
- **Deterministic:** ties broken by f, then h, then tile order, so a seed reproduces every path.
- **Bounded:** a search reads only a rectangle (the start and goal plus a margin) and stops after a node budget.
- **Options considered:**
  - Jump Point Search: faster on open uniform grids, but it needs uniform costs (Decision 4's terrain costs break
    that) and a footprint-aware jump rule; Godot drops weights when JPS is on for the same reason. Rejected for now.
  - Flow fields (a Dijkstra map from one goal): the right tool for many creatures chasing the player (TODO's crowd
    case), wasted on one walker. Left to the NPC work.
  - HPA* across neighborhoods: for routes hundreds of tiles long, which a click never makes. Left to the NPC work.
- **Chosen:** A*, with JPS a later optimisation only if the benchmarks call for it.

### Decision 2: a budget per search, and at most one player search per step

- **Node budget** 4096 per search (tuned in Phase 1): a click lands within the 32-tile sight radius, and a
  detour around one room costs a few hundred nodes.
- **Search rectangle:** the bounding box of start and goal widened by 16 tiles, clipped to the loaded map. A route
  that needs to leave it is treated as unreachable from here (Decision 5's nearest point).
- **When the player searches:** only when a step is about to be taken (the lock is clearing) and the destination
  changed or the path stopped being valid (Decision 8). Holding the button changes the destination every frame;
  that costs a tile comparison, not a search. So the player searches at most once per step, on the frame they step.
- **Target:** a 3x3 player's search to a tile 32 away across a generated floor under 0.2 ms Release, and nothing per
  frame while walking a valid path. Measured in Phase 1 and again in Phase 7.
- **Synchronous, on the main thread.** One search per step fits. A queue and worker searches are for NPCs (TODO).

### Decision 3: footprint-aware paths: the edges are `CanStep`, the goal is a set

- **Nodes are footprint origins** (`TransformComponent.Position`), and a step is allowed exactly when
  `MovementCandidates.CanStep` allows it for the entity's size. Every path is therefore walkable by construction, and
  a test holds every consecutive pair of every path to `CanStep`.
- **A clicked tile is reached when the footprint covers it.** For a 3x3 player there are nine origins that cover a
  tile; all are goals, and the heuristic is the octile distance to the nearest of them. Among equal costs, the one
  that centres the footprint on the tile wins.
- **An entity is reached when the footprints touch** (the rule `ContainerAccess` already uses for reach): the goals
  are the origins whose footprint touches the target's, so a 3x3 player stops beside a 2x2 chest, not on it.
- **Footprint occupancy per node** is `CanOccupy` over every tile of the footprint (9 reads for 3x3). If that is the
  cost that matters in Phase 1, a clearance cache over the search rectangle is the fix (a tile's largest open square),
  measured before it is built.

### Decision 4: costs: walls block; terrain and auras cost more or less than neutral

- **Blocked:** what `CanStep` refuses -- walls, blocking floors, off the map and unloaded neighborhoods.
- **Creatures** are handled in Decision 8, not baked in from far away: a Blocking creature 20 tiles off will have
  moved before the player gets there.
- **Neutral is 1:** plain terrain with no effects, and no aura reaching the tile.
- **A path cost on terrain and on auras** (content, `"pc"` on the Terrain and Auras tables, default 1, written above
  version 1 by each owning module's codec, edited on the Terrain and Auras tabs; nothing stored per tile):
  - above 1 for what hurts (Lava 8, burning floors, the Toxic auras), so a path goes around unless there is no
    other way;
  - below 1 for what helps (Holy Ground, the Healing Shrine's aura), so a path goes out of its way to cross it;
  - never 0 or below: the reader clamps to a floor (0.25, tuned in Phase 2), so a cheap tile can never make a path
    wander without end, and A* stays exact (Decision 1).
- **A tile's cost** is its terrain's multiplier times that of every aura the field holds there (`AuraField`'s
  coverage bit first, so open ground costs one read), clamped to the floor. Pulse sources (carriers that move) are
  left out: by the time the player arrives, the carrier has moved.
- **Only what the player knows:** costs are read on explored tiles; an unexplored tile is neutral (Decision 9).
- **Force Move ignores every cost** (Decision 11), above and below neutral alike, so a Shift-click goes straight,
  through the lava and past the shrine.
- **Rejected:** inferring a cost from a terrain's or aura's effects. No rule infers well what helps and what hurts
  (Holy Ground and lava both have contact effects); the designer says so on the record.

### Decision 5: an unreachable click walks to the nearest reachable tile

- **Nearest** is the explored node closest to the goal (octile distance), ties broken by the shorter path. This is
  what the A* already has in hand when it fails, so it costs nothing extra.
- **If the player already stands at it**, nothing moves and the cursor shows the refusal (the existing refusal
  cursor), so a click is never silently dead.
- **The destination marker** (Decision 14) sits on the tile actually walked to, with the clicked tile marked as
  refused, so the player sees why it stopped short.

### Decision 6: the destination is Game's; `PlayerCommands` follows the path

- **`PlayerCommands.MoveTo(tile, MoveToKind)`** (Walk, MoveOnly, ApproachEntity) and **`HoldMoveToward(tile)`** for the
  held button. The destination is written to `MovementComponent.TargetMapPosition`, so Admin Mode's inspection shows
  it with nothing added.
- **The path is held by `PlayerCommands`** (a reused buffer of origins) and followed from `Flush`: when nothing is
  buffered and no WASD direction is held, the next path step is written through `IntentWriter.Step` once the lock
  clears. `PlayerCommands` stays the one writer of the player's step.
- **Ends:** arriving, a new move command (a click, a WASD press -- newest wins), an activation queued (casting stops
  walking, as in every game surveyed), Dodge, an interruption (Stagger, Paralysis), death, or Escape. A right tap
  does not stop a walk, so the menu can be opened while walking.
- **Releasing a held button keeps the last destination**, as Diablo does: a hold and a click end the same way.
- **During a windup:** a click is refused with cursor text ("Can't move during a windup"), as the targeting switch
  is; a held button resumes walking toward the cursor once the windup ends, as held WASD does.
- **While paused:** a click is refused with "Denied while Paused", as activations are.
- **Rejected:** a path-follow component on the player driven by a new system. It would be a second writer of the
  player's step beside `PlayerCommands`. The component shape belongs to NPCs (Decision 15).

### Decision 7: the map window sees a press and a held button

- **UIEngine gains a press-and-hold hook on an element** (`OnContentPressAction(position, modifiers)`,
  `OnContentPressHeldAction(position)` every frame while the button stays down and the press began on the element,
  `OnContentPressReleasedAction`), beside the release-time click it has today. Nothing game-specific: any map-like
  control can use it.
- **Moving starts on the press**, not the release, as in every game surveyed: a release-time click feels a frame
  behind and makes hold-to-move impossible.
- **An armed action still confirms on the click** (release), as today. A press while armed does nothing else, so
  aiming never walks.
- **A press that turns into a content drag** (an item dragged onto the map) never moves: drags start elsewhere and
  drop onto the map, so the map never sees their press.

### Decision 8: re-pathing: on a changed destination, a wall, a creature in the way, new knowledge

- **The held button** changes the destination to the hovered tile every frame; a search follows at the next step
  only if the tile changed (Decision 2). Over the player's own footprint, the walk stops.
- **A wall written or removed** (`World.SightVersion` moved): the rest of the path is checked step by step with
  `CanStep` (a few hundred reads at most) and searched again only if a step fails.
- **A creature in the way:** before each step, `CanStep` is asked with creatures included. If it fails, search
  again counting Blocking creatures within 3 tiles of the player as walls, everything further as passable. If that
  fails too, wait up to 0.5 s for it to move, then stop and show the refusal.
- **What the player knows:** newly seen walls on the path trigger the same check as a wall written (Decision 9).
- **One check, however much changed at once.** Every trigger -- walls written, walls seen, creatures found in the
  way, a cost changed, the target moving -- only marks the path stale. The check, and a search if it fails, run
  once, before the next step. Ten walls revealed by one sight refresh, or a wall and two goblins in one frame, cost
  one check and at most one search.
- **A neighborhood unloading** under the path ends it (the player's own neighborhood never unloads).

### Decision 9: paths use what the player knows

- **Option A, everything:** the search reads the real map. Clicking into the dark draws a path that bends around
  walls nobody has seen, which reads the map for the player -- a leak of exactly what part 2 hides.
- **Option B, explored as it is, unexplored assumed open** (the "free space" assumption of robot navigation): the
  path heads straight into the dark, and when sight reveals a wall on it, it is searched again. This is how a
  person walks in an unknown building, and it costs only the re-check Decision 8 already has.
- **Option C, explored tiles only:** clicks into the dark walk to the nearest explored tile and stop. Safe, but it
  makes exploring a click at a time.
- **Chosen: B.** It leaks nothing, explores smoothly, and the step rule still refuses what the path got wrong.

### Decision 10: the left button walks, or walks to something and uses it

- **On floor:** walk there (`MoveTo`, Walk).
- **On a container, pile, corpse or shop the player can open:** walk until the footprints touch, then open it through
  `TryOpenContainer`. **The map menu's "Loot"/"Shop" does the same** when out of reach: today it is disabled there;
  it becomes "walk there, then open", one path for both (`ContainerAccess` decides when it is reached). A double-click
  no longer has a job here.
- **On a hostile creature, with nothing armed:** walk until the footprints touch and stop. Nothing is attacked
  without an armed action.
- **With an action or item armed, a click walks into range, then uses it** (`MoveTo`, ApproachToUse), whether the
  click is on an entity (Target mode marks it) or a tile:
  - **The goals are every footprint origin the confirm would be allowed from** (`TargetResolution.IsAimAllowed` for
    that aim: the range band, the aim's line of sight, a path's first leg), so the search stops at the nearest place
    the action can be used from. A ranged attack walks only until its target is within maximum range and in sight,
    never into melee; one with a minimum range never walks inside it.
  - **On arrival the action is confirmed** through the call a click in range makes
    (`ActionTargetingController.TryConfirmActivationAtTile`, then `PlayerCommands.QueueAction`), against the target as
    it is then: a marked entity that moved is followed (its goals move with it, re-pathed before the next step,
    Decision 8); a Ground aim lands on the tile clicked.
  - **Already in range:** confirmed at once, as today.
  - **No origin allows it** (out of reach behind walls, past the search's bound): refused with the activation's own
    refusal at the cursor, and nothing walks. Never "walk to the nearest point and fire anyway".
  - **The arm is kept while walking** and shown on the hotbar; a right tap or Escape disarms and stops the walk; a
    new click re-aims; cooldown and lock are checked on arrival, as for any confirm.
  - **A dodge never walks:** it steps from where the player stands (Decision 12).
- **What is hit** is what `MapPointerHit` names (seen occupants only), topmost first, so an unseen creature is never
  walked at.
- **A bindable default attack** -- a left-click skill with a race-driven default for the player, as Diablo's primary
  skill -- is its own feature (TODO, Game, High: "Default attack: a bindable action, race-driven for the player").
  Until it lands, a plain click on a hostile walks up to it.

### Decision 11: modifiers

| Gesture | Meaning | Why |
|---|---|---|
| Left press / hold | Walk / interact; with something armed, walk into range and use it (Decisions 7, 10) | Universal |
| Shift + left | **Force Move**: walk to the tile, ignoring what stands there and every path cost, above or below neutral | Diablo's Force Move, PoE's Move Only; Shift's "stand still" means nothing here, since a click never attacks |
| Ctrl + left | **Inspect**: select the tile, or the entity on it, for the inspector -- today's left click, Admin Mode's included | Free, and keeps the inspector one click away |
| Left double-click | **Free** | Its only job (opening a container) is now the plain click |
| Left Alt | Target/Ground mode, unchanged | Already bound |
| Right tap | Cancel if anything to cancel, otherwise the tile's menu, unchanged | Every non-default action |
| Right drag | **Nothing** outside Admin Mode (Decision 13) | |
| Escape | Cancel order today, then stop the walk | |
| Middle button, buttons 4/5 | Free in part 3; later hotbar slots (TODO, Presentation, Low: "Mouse button hotbars") | |

- **Part 4 note:** item labels on the ground on a held key (Alt in every game surveyed) collide with Left Alt's
  targeting switch. Part 4 decides; Right Alt or a toggle are the candidates.
- **The menu gains "Walk here"** on the tile's group, the menu twin of the click, and "Inspect" stays.

### Decision 12: a dodge goes at once toward the cursor

- **The key of the slot holding a dodge dodges on the press**, no arming. Dodge is on F only by default; the player
  rebinds it like any action, and whichever slot holds it behaves this way. The step is one tile of the footprint
  toward the cursor (`DodgeFootprint.StepDirection` with the hovered tile), or toward the held WASD direction when one
  is held (Path of Exile 2's rule: keys beat cursor). The cursor inside the footprint and no key held, or a blocked step: a dodge in place,
  refusal cursor.
- **Kept:** the cooldown (the lock), cancelling a windup, being held in place, the dodge glow and step tiles. A
  dodge stops a walk; a held button resumes it after.
- **Other actions still arm and confirm**, and the re-press rule (a re-press confirms at the cursor) is unchanged for
  them. A dodge loses the double-tap auto-target, which it never needed.
- **Any dodge** (`Dodges.IsDodge`, not Dodge's Guid) gets this, so an enhanced dodge does too.
- **Mouse buttons** reach a dodge once mouse button hotbars exist (TODO, Presentation, Low): the middle and extra
  buttons as slots, taken from the existing slot count. Part 3 binds no mouse button by hand.

### Decision 13: the camera stays on the player

- **Right-drag panning is removed from the map**, with `TileMapCamera.BeginDrag`/`ApplyDrag`/`EndDrag` kept for the
  Workshop's Map tab, which pans. Home's "follow again" goes with it.
- **Admin Mode keeps right-drag panning** for looking around while testing, and the camera snaps back to the player
  when Admin Mode turns off.
- **Smooth following** (easing toward the player instead of snapping a tile a step) belongs with part 4's
  animation work; nothing here prevents it.

### Decision 14: the path preview

- **Options:**
  - A, the active path only: small marks on each tile of the walk ahead and a ring at the destination, gone as they
    are passed.
  - B, A plus a live preview from the player to the hovered tile whenever nothing is armed: what a click would do,
    tactics-game style. Constant noise over the map, and a search per hovered tile change.
  - C, a destination ring only, as Diablo's click marker.
- **Chosen: A**, drawn in the overlay (`MapOverlayTexels`, a new tile mark) and the destination as a `MapGroundMark`,
  so part 4's isometric gets it through the projection. Marks are drawn only on tiles the player has explored, so the
  free-space path into the dark doesn't sketch the dark. A refused click (Decision 5) flashes a red mark on the
  clicked tile.
- **Text hovers over the destination naming what arriving will do**, when it does anything: the armed action's or
  item's name ("Fireball"), "Loot", "Shop". A plain walk shows none. It is a cue, so never darkened; built once when
  the walk's purpose changes (a `KeyedCache`), never per frame; and gone when the walk ends. Over a marked entity it
  follows the entity.
- **Admin Mode** also draws the last search's explored nodes, tinted, for debugging.

### Decision 15: NPCs share the search, not the follower, in part 3

- **The search and the game's rules** (`Game.Modules.Movement.PathRules` over `CanStep`, path costs, creatures near
  the walker) are written for any entity, and tested with NPC-sized footprints.
- **Part 3 wires only the player.** Engage chasing, Flee's safety map, the request queue with a per-frame node budget
  and worker searches, flow fields and tier rules stay in TODO's "Grid pathfinding and navigation", which this plan
  trims to what is left.

### Decision 16: WASD stays beside the mouse

- Both drive the one command slot, newest wins: a WASD press ends a walk, a click overrides held WASD. Costs nothing
  to keep, and Path of Exile 2, Diablo IV and Last Epoch all ship both.

### Decision 17: measured before and after

- **Baseline** `pre-pathing` (Release), headless and windowed, as part 2 did.
- **A walking benchmark:** `--benchmark-player-walk` (like `--benchmark-camera-pan`): the player is given seeded
  destinations through `PlayerCommands.MoveTo`, so searching, following and re-pathing run in headless and windowed
  runs. The baseline can't run it; Phase 3 compares it against WASD-free headless on the same build, and Phase 7
  against Phase 3.
- **Targets:** Decision 2's 0.2 ms search; nothing per frame while following; headless frame within noise.

## Phases

Each phase ends with the full test run, an in-game check where something is visible, and a stop for your check.

### Phase 0: baseline

- `-SaveBaseline -BaselineName pre-pathing` (Release), then headless and windowed runs.
- Nothing visible.
- **Built 2026-12-17** (Release, seed 1, frames 600-3600; ms/frame). Baseline build:
  `Log/phase-benchmarks/baseline-build-release-pre-pathing` (commit 4d1759d1, with uncommitted work already in the
  tree: `LightField`, `MapLightTexels` and their tests, TODO.md and this plan).

  | Run | Result | Saved |
  |---|---|---|
  | Headless, 5 runs | `EcsContext.Update` 1.344 (`NpcDecisionSystem` 0.522, `AuraSystem` 0.385, `MovementSystem` 0.084, `SightSystem` 0.001); fingerprint 0F5936A6D0B3D2CE | 20261217-145148 |
  | Windowed | `EcsContext.Update` 1.817, `Shell.Draw` 0.357, `Draw.Base.MapWindow` 0.279, `Update.Base.MapWindow` 0.013; worst frame 15.0 | 20261217-145305 |
  | Camera pan | `EcsContext.Update` 1.839, `Shell.Draw` 0.274, `Draw.Base.MapWindow` 0.202, `Update.Base.MapWindow` 0.103; worst frame 14.1 | 20261217-145414 |

  - Nothing flagged against the previous saved runs (part 2's Phase 7); the headless table sat about 10% under it,
    the machine's own drift.
  - The pan run is kept because a walking player rebuilds the map's images as the camera follows, as the pan does.
  - Later phases compare headless by `-Compare -BaselineName pre-pathing` (both builds side by side), and Phase 3
    adds `--benchmark-player-walk`, which this baseline can't run.

### Phase 1: the search (Engine.Tiles)

- `GridPathSearch`, `IGridPathRules`, the reused node store and heap, nearest-reachable on failure, the bound and
  budget.
- Tests: optimal against a brute-force Dijkstra on random grids; every step of every path passes the rules; a 1x1,
  2x2, 3x3 and 5x5 walker through corridors one tile too narrow and just wide enough; the corner rule; unreachable
  goals give the nearest tile; ties are deterministic; the budget and rectangle are kept; no allocation once warm.
- A throwaway Release timing (as part 2 did) at 1x1, 2x2, 3x3 on a generated floor; a clearance cache only if
  occupancy reads dominate.
- No callers; nothing visible.
- Tests also cover costs below neutral: a cheap tile pulls a path aside only while the detour pays, and the
  heuristic scaled by the cheapest cost still finds the optimum.
- **Built 2026-12-17.**
  - **`Engine.Tiles.GridPathSearch`** (A*, one instance per caller, node budget given at construction), searching a
    `GridPathArea` (a rectangle on one layer; `Around(start, goal, margin)`) by an `IGridPathRules` struct: `CanStep`,
    `EntryCost` (a multiplier, neutral 1), `CheapestEntryCost`, `IsGoal`, `DistanceToGoal`. Steps go into the caller's
    list, start left out. `GridPathResult`: `ReachedGoal` or `StoppedShort`, the end tile, the cost, the nodes expanded
    and whether the budget was spent. `GridDistance.OctileDistance` added beside the other distances.
  - **Storage:** a node record per tile of the area (cost, parent, reached and closed generation stamps, so nothing is
    cleared between searches) and a binary heap with lazy deletion, both grown only for a larger area.
  - **Nearest when stopped short:** the expanded tile with the least `DistanceToGoal`, then the cheaper walk, then tile
    order; the start itself when nothing nearer was reached.
  - **Tests** (`GridPathSearchTests`, 26): the cheapest walk, as a brute-force Dijkstra finds it, for 1x1, 2x2, 3x3 and
    5x5 walkers over random walls (20 trials each) and with costs from 0.25 to 8, every step keeping the rule and the
    reported cost equal to the walk's; a gap as wide as the footprint is passed and one tile narrower is not, 1x1 to
    5x5; a diagonal with one flank open is taken and one between two corner walls is not; a walled-in goal gives the
    walk to the nearest tile; a start already nearest gives no steps; a start on a goal expands nothing; the same path
    from a fresh instance and after other searches; a spent budget stops at the nearest expanded tile; nothing outside
    the area; a cheap tile one row aside is crossed and one eight rows aside is not; dear tiles are walked around
    unless a corridor leaves no other way; no allocation once warm, 1x1 to 3x3.
  - **Results:** Tests 5890/5890, Workshop.Tests 568/568, Analyzers.Tests 47/47; the solution builds with 0 errors.
  - **Cost** (a throwaway Release timing, not kept; 400 start-goal pairs up to 32 tiles apart on a generated 1024
    neighborhood, area margin 16, every tile read through `World.IsOnMap`/`IsCellBlocked`, each case run once to warm
    up first; ms per search):

    | Walls | Footprint check | 1x1 median / p95 | 2x2 | 3x3 | 3x3 nodes median / max |
    |---|---|---|---|---|---|
    | the generated floor alone | every tile | 0.032 / 0.061 | 0.045 / 0.081 | 0.071 / 0.156 | 23 / 133 |
    | the generated floor alone | entered tiles only | 0.023 / 0.044 | 0.018 / 0.050 | 0.013 / 0.028 | 23 / 133 |
    | rooms | every tile | 0.016 / 0.102 | 0.037 / 0.192 | 0.063 / 0.255 | 77 / 574 |
    | rooms | entered tiles only | 0.016 / 0.095 | 0.022 / 0.115 | 0.047 / 0.177 | 77 / 574 |

    - **The generated floors have almost no walls** where the player walks (none in a 300x300 sample of the
      generated neighborhood: `TestMapBuilder` lays open ground with the hallway cross and areas), so the "rooms" rows
      add synthetic walls over the real map reads: a wall every 16 tiles both ways with 4-wide doorways, and pillars.
      No pair hit the budget; the worst took 710 nodes (1x1).
    - **The 3x3 target (Decision 2's 0.2 ms) holds at the median everywhere, and at p95 only when the rules check the
      tiles a step enters**, not the whole footprint: the footprint the walker stands on is already known to be open, so
      a straight step need read only its new edge (3 tiles for 3x3, not 9). The worst single search was about 0.5 ms,
      once per step on a long detour. **For Phase 2:** `PathRules` checks entered tiles only, and a test holds it to
      `MovementCandidates.CanStep` on every step it allows or refuses. No clearance cache: occupancy is a small part
      once only the edge is read.
    - The first two rows' 1x1 figures should be equal (an entered-tiles check of a 1x1 is the whole tile); their gap
      is the timing's own noise, about 30% on figures this small.

### Phase 2: the game's rules

- `PathRules` (Game.Modules.Movement) over `CanStep`; footprint goal sets for tiles, entities and "where this aim is
  allowed" (Decision 10); the knowledge rule (Decision 9); path costs on terrain and auras (`"pc"`, both codecs above
  version 1, the floor clamp; Lava, burning floors and the Toxic auras above 1, Holy Ground and the Healing Shrine's
  aura below); Force Move's rules (no costs).
- Tests: a path's steps are what `MovementSystem` takes; a 3x3 reaches a tile it covers and stops touching a chest;
  an unexplored wall is walked at and an explored one around; lava is avoided unless it is the only way; a path bends
  to cross Holy Ground when the detour is short and not when it is long; Force Move goes straight through both; a
  ranged aim's goals are at the edge of its range and in sight, never adjacent, and a minimum range is kept.
- Workshop: the Terrain and Auras tabs show the new field. Nothing else visible.
- **Built 2026-12-17.**
  - **Path cost** is content: `"pc"` on the Terrain and Auras tables (`TerrainDefinition.PathCost`,
    `AuraDefinition.PathCost`, default 1, from 0.25 to 64: `Game.World.PathCosts`), in each codec's schema, so the
    Terrain and Auras tabs edit it. A cost outside the bounds, or not a number, fails the record
    (`TerrainContentValidation`/`AuraContentValidation.ProblemsOf`). `TerrainRegistry.PathCost(typeId)` flattens it
    beside `BlocksMovement`.
  - **No content version bump**, a change from the phase text: a field added with its default changes no existing
    file (CLAUDE.md), and a bump would rewrite the header of every table an aura grant appears in.
  - **Master costs:** Lava terrain 4 and its aura 2 (8 on the lava, 2 within 3 tiles of it), the Poison (Toxic
    Idol) and Toxic auras 3, Holy Ground terrain 0.5 and its aura 0.75 (0.375 on it), the Healing Shrine's aura 0.5.
    No burning floor exists yet. Tune by eye in Phase 3.
  - **`Game.Modules.Movement.Pathing`:**
    - `PathRules`, the `IGridPathRules` struct. Its steps are `MovementCandidates.CanStep` for a walker of its size,
      reading only the tiles a step enters (Phase 1's finding). Creatures are not walls (Decision 8 is Phase 3's).
    - **What a walker knows** is `Game.World.IExploredTiles`, which `PlayerSight` implements. An unexplored tile is
      open and neutral; a tile off the map or unloaded is closed. Null knows every tile (NPCs later).
    - **What a footprint pays** is its costliest tile when any is above neutral, else its cheapest, clamped at 0.25.
      A 3x3 pays for lava under any of its tiles, as contacts hit per tile, and gains from Holy Ground under any.
    - **Force Move** is the same rules with no cost reader: every tile neutral.
    - `PathGoal`: `Covering(tile)`, `Touching(entity footprint)` (the Chebyshev-1 reach `ContainerAccess` uses, so a
      walk stops beside a chest, not on it), and `AimingAt(tile, ranges, sight rule)`. The last is every origin
      `Engine.Tiles.AimRule.IsAllowedFrom` allows. `TargetResolution.IsAimable` now calls the same rule, so a walk into
      range and a confirm can't disagree. Its estimate is the straight-line gap from the footprint less the range.
    - The aim goal's sight reads the real walls, as the confirm does: a walk into range never stops where the confirm
      would refuse. The cover goal doesn't prefer the origin that centres the footprint (Decision 3's tie-break);
      left until a click shows it matters.
  - **`PathCostReader`:** a tile's floor cost times every field aura's reaching it (pulse sources left out).
    `PrepareForSearch(area)` before each search does three things:
    - gathers the auras in the field whose cost isn't neutral;
    - **scopes the cheapest cost to the search's area**: the area is scanned only when some cheap terrain or aura
      exists in the session;
    - starts a cost cache over the area, so each tile is read once per search.
  - **Why the scoping:** a session-wide cheapest (0.375, Holy Ground's, which the starting area holds) scaled every
    search's estimate down. A 3x3 search then expanded about 30 times the nodes: median 763, 0.75 ms.
  - **Tests** (`PathRulesTests`, 21):
    - a step is allowed exactly when `MovementCandidates.CanStep` allows it (1x1 to 3x3 over random walls, every
      step from every open origin);
    - paths around walls are walkable step by step and end covering the tile;
    - a 3x3 stops touching a 2x2 chest;
    - an unseen wall is walked at and a seen one around;
    - lava is walked around unless a corridor leaves no other way;
    - Holy Ground one row aside is crossed and thirty rows aside isn't;
    - Force Move goes straight (cost 28 for 28 tiles);
    - terrain and aura costs combine as stated;
    - an unseen tile costs neutral;
    - a footprint pays its costliest tile and gains its cheapest;
    - the cheapest cost is the area's own;
    - no tile costs less than the rules declare;
    - a ranged aim stops at its range, in sight, around a wall;
    - a minimum range is walked out of;
    - `IsAimable` is the aim rule;
    - out-of-bounds costs fail both records.
  - **Results:** Tests 5911/5911, Workshop.Tests 568/568, Analyzers.Tests 47/47; the solution builds with 0 errors.
  - **Cost** (throwaway Release timing, not kept): on the generated neighborhood with its shrines and Holy Ground,
    400 pairs up to 32 tiles apart, with costs:

    | Footprint | Median | p95 | Worst | Nodes median / p95 |
    |---|---|---|---|---|
    | 1x1 | 0.062 ms | 0.21 | 0.43 | 47 / 383 |
    | 3x3 | 0.093 ms | 0.36 | 0.81 | 108 / 515 |
    | 3x3 with Phase 1's rooms | 0.129 ms | 0.42 | 1.22 | 198 / 737 |

    - Force Move (no costs) on the same pairs expands 23 nodes at the median for 3x3. The gap is the weaker estimate
      wherever a cheap tile is near: the price of exact detours onto Holy Ground.
    - **Decision 2's 0.2 ms holds at the median, not at p95.** At most one search a step, never per frame, so a
      0.4 ms search on a step is acceptable. Phase 7's walking benchmark measures it in play.
    - If it isn't acceptable, the cheaper fix is to scale the estimate by neutral (a bounded overestimate: detours
      onto cheap tiles found only near the straight path).
    - Timings this sitting were noisy: the same no-cost searches ran 0.012 to 0.046 ms median across runs. The node
      counts are the steady figures.

### Phase 3: following, and a plain click

- `PlayerCommands.MoveTo`, the path buffer, `TargetMapPosition`, every end in Decision 6, re-pathing with the stale
  mark (Decision 8), the windup and pause refusals. The UIEngine press hooks (Decision 7). A left press on floor
  walks; Ctrl+click takes today's select. The overlay's path marks and destination ring (Decision 14).
  `--benchmark-player-walk`.
- Tests: Game (walks a path; re-paths on a wall built across it and on a creature stepping in; several walls and
  creatures in one frame cost one check and at most one search; gives up after the wait; stops on WASD, an
  activation, a dodge, Escape, a Stagger; refused in a windup), Presentation (`MapWindow` press walks, Ctrl+click
  inspects, an armed click in range still confirms), UIEngine (press, held and released reach the element; a drag
  never does).
- In game: click across the starting area; click behind a wall; click into the dark and watch it re-path when the
  wall shows; click a wall; walk while a goblin steps in front; WASD mid-walk; cast mid-walk; Escape; Ctrl+click a
  goblin to inspect it.
- Measured: the walking benchmark against a plain headless run.
- **Built 2026-12-17.**
  - **`PlayerWalk`** (Game.Modules.Actions), owned by `PlayerCommands` (`Walk`, built in `GameCommands`): the path, a
    search of its own (4096 nodes) and a `PathCostReader`. `PlayerCommands.MoveTo(tile)` searches at once and returns
    a `PlayerWalkRefusal`: `DuringWindup`, or `NoWayCloser` when no step gets nearer (that refusal starts nothing and
    leaves a walk under way as it was). The destination is `MovementComponent.TargetMapPosition` while walking.
  - **Following:** `Flush` writes the next step through `IntentWriter.Step` when nothing is buffered, no key is held,
    the lock is clear, no activation is pending and the player is at rest, exactly as a held WASD step.
  - **Ends** (`PlayerWalkStop`, raised by `PlayerWalk.Stopped`): Arrived (also the nearest reachable tile), Replaced (a
    move, an activation or a dodge queued, another walk), Stopped (`StopWalking`: Escape once nothing armed or pending
    was cancelled), Interrupted (`EntityInterruptedEvent` or `EntityDiedEvent`), Blocked. A right tap ends nothing.
    An activation the game refuses to queue (not ready in time) doesn't end the walk.
  - **Stale, then one check:** walls or what the player has seen changed and a step ahead no longer passes; a source
    of an aura with a path cost placed or removed within its reach of the path's rectangle; the player not where the
    path expected; the path run out. One search, before the next step.
    - **Why the rectangle:** every Healing Shrine in the window puts its aura into the field once, in the first three
      frames (about 9,500 of them, seed 1), while the benchmark's first walk is already under way. Counting every
      change marked the path stale for all of them; it isn't a steady cost (checked by a side session: no churn).
  - **A creature in the way:** the next step is asked with creatures included. If it fails, one search with the
    Blocking creatures within 3 tiles as walls, followed only if it gets as near the goal and its first step can be
    taken now (a detour that fails leaves the path as it was). Otherwise the walk waits, searching nothing, until
    the step opens or 0.5 s pass, then stops Blocked.
  - **A wall in the dark walked into** (added; not in the plan): the free-space rule plans through unexplored walls,
    so a step can be refused by one. The walk remembers each unexplored wall in the step's rectangle as known for
    the rest of the walk (`PlayerWalk` is its own `IExploredTiles` over the player's sight) and searches again.
    Without it the walk would wait at the wall and stop Blocked.
  - **UIEngine press hooks:** `Element.HandlePress` (`OnContentPressAction(position, modifiers)`, returning whether it
    takes the press), `OnContentPressHeldAction` every frame the button stays down, `OnContentPressReleasedAction` on
    release, before the click. Offered from the element under the cursor up through its ancestors, only for a plain
    press on content: no header, scrollbar, window move or resize, or content drag source.
  - **The map:** a left press walks to the tile under it (`PlayerMovementController.WalkTo`), not while anything is
    armed (the click confirms, as before) and not with Ctrl held. Ctrl+click is the inspector's select. A plain click
    selects nothing; it still notes its tile, so a double-click on a chest, pile or corpse opens it until Phase 4
    gives the click that job. Refusals at the cursor (`WalkRefusalCursorText`): "Denied while Paused" and "Can't move
    during a windup". `NoWayCloser` shows nothing yet: Phase 4's red mark.
  - **The overlay:** a faint wash on each tile still ahead (under the footprint's middle) and a ring
    (`MapGroundMark`) under the footprint the walk ends on, on explored tiles only (`PlayerWalkPalette`).
  - **A 3x3 player stops once its footprint covers the tile**, so walking right it stops with its right column on
    it. Decision 3's centring tie-break is still not built.
  - **`--benchmark-player-walk`** (`BenchmarkPlayerWalk`, GameShell, headless and windowed): a fixed tour of twelve
    destinations around where the player stands, the next as each walk ends. Headless prints the walks, the
    searches and what walking cost (outside `EcsContext.Update`, so in no row).
  - **Tests:**
    - `PlayerWalkTests` (15): walks the whole way and clears the destination; a 3x3 stops covering the tile; around a
      wall built across the path; several walls at once cost one search; a wall away from the path costs none;
      around something standing in the way; waits, then stops Blocked; a wall in the dark learned and walked around;
      ended by WASD, an activation, a dodge, `StopWalking`, an interruption; refused in a windup; refused where nothing
      is nearer.
    - `MapWindowTests` (+5): a press walks and selects nothing; Ctrl leaves the press to the click, which selects; a
      plain click selects nothing; armed leaves the press to the click; paused walks nowhere.
    - `PressHookDispatchTests` (4): press, held and released in order before the click; the keys held; a press not
      taken gets nothing more; a drag source's press is never offered.
    - Tests 5935/5935, Workshop.Tests 568/568, Analyzers.Tests 47/47.
  - **Measured** (Release, seed 1, frames 600-3600, headless):

    | Run | Result |
    |---|---|
    | A/B against `pre-pathing`, nobody walking | `EcsContext.Update` 1.512 against 1.494 (-1.2%), same world (0F5936A6D0B3D2CE); nothing flagged. Saved `ab-20261217-154456`. |
    | Walking (5 runs, before the aura-rectangle change) | `EcsContext.Update` 1.247; `SightSystem` 0.0067 (0.0013 standing: sight is recomputed as the player moves); worst frame 7.5-8.0 ms. Saved `20261217-154545`. |
    | Walking, after it (one run) | 8 walks, 22 searches; walking 0.012 ms a frame on average, outside every row. |

    - The two halves of the first walking run aren't comparable with the A/B: different worlds once the player
      moves, and this sitting's machine drifted about 30% between runs (a whole-table shift).
    - **A search costs about 1 ms in play** (0.7 to 2.2 ms), against Phase 2's 0.1 ms median: the tour's
      destinations lie in rooms and behind walls, so most searches spend much of the budget. At most one a step, so
      acceptable; Phase 7 tunes the budget and margin if a click feels it. The slowest walking frame, 18 ms, is the
      first (JIT).
  - **Left for later:**
    - A neighborhood unloading under the path doesn't end the walk by itself: its tiles become off the map, so the
      next check finds the step closed and searches again.
    - Terrain whose path cost changes (lava laid) doesn't mark the path stale.

### Phase 4: hold, Force Move, walking to use

- Hold-to-move with the destination following the cursor; release keeps the last; the held button resumes after a
  windup, an activation or a dodge.
- Force Move on Shift; a click on a container, pile, corpse or shop walks there and opens it; the menu's
  "Loot"/"Shop" do the same; "Walk here" in the menu; a click on a hostile walks up to it; an armed action or item
  confirmed out of range walks into range and confirms (Decision 10); the destination's text (Decision 14); the
  refusal cursor and mark on unreachable clicks.
- Tests: holding re-paths only at steps; a held cursor over the player stops; Force Move ignores the chest under it
  and the lava in the way; menu and click open the same container the same way; an armed ranged attack clicked on a
  far goblin stops at its range with the goblin in sight and fires; an armed melee attack walks adjacent; a marked
  goblin that moves is followed; Escape disarms and stops; an aim no origin allows walks nowhere and says why.
- In game: hold and sweep the cursor around a room; hold into a corner; Shift-click a chest and walk over lava with
  Shift; click a chest across the room and read "Loot" over it; use the menu's Loot from afar; click a goblin; arm
  Magic Missile and click a goblin across the room (it stops at range, reads "Magic Missile", then fires); arm Power
  Attack and click it (it walks up, then swings); walk past lava and a Healing Shrine and watch the path bend.
- **Built 2026-12-17:**
  - **Game.** `PlayerWalkTarget` (Tile, Entity, Aim; `IsForceMove`) is what a walk is for. `PlayerCommands.MoveTo(tile,
    isForceMove)`, `MoveToEntity` (Touching its footprint, followed as it moves, rebuilt and re-searched at the next
    step; destroyed, the walk stops `TargetGone`), `MoveToUse(effectiveSpec, selection)` (AimingAt: the spec's aim
    ranges and line of sight, from the marked entity's aimed footprint tile when one is marked) and `HoldWalkTo`.
    New refusals: `AlreadyThere`, `OutOfReach` (an aim no reachable tile allows: nothing walks), `TargetGone`; new
    stops: `ArrivedShort` (the path ran out before the goal; it used to read as Arrived, so an arrival purpose never
    runs on it) and `TargetGone`. The same target refused from the same tile is answered from the last refusal with
    no search, so a held button over an unreachable tile costs nothing. Force Move searches with no cost reader and
    ignores aura reach changes.
  - **Hold.** `Retarget` changes the goal and marks the path stale, searching only at the next step; a goal already
    covered (the cursor over the player) stops the walk. A held press waits while a command is buffered or an
    activation pending, then starts again, so it resumes after a windup, an activation or a dodge.
  - **Map.** A press: Shift is a Force Move to the tile (nothing opens); otherwise the topmost seen occupant other than
    the player decides -- a container opens in reach, or is walked to and opened on arrival; anything living is walked
    up to; nothing walks to the tile. Ctrl leaves the press to the click (selection). An armed click out of range
    walks into range and confirms there (`ActionTargetingController.TryGetWalkIntoRangeAt`, `ArmedWalk`); in range
    it confirms as before. Escape and right tap stop a walk-to-use with the disarm. **The double-click is gone**: a
    press already opens a container, so it has no job.
  - **Menu.** The tile's structure and terrain headers always show, followed by "Walk here", so an empty tile opens a
    menu now; Loot/Shop are enabled out of reach (walk there, then open), through the same `OpenOrWalkToContainer`
    as the press.
  - **Drawn.** The arrival purpose's label (the action's or "Loot"/"Shop") one tile over the target's footprint or the
    destination, outlined (`LabelRenderer`, no cache: the text is a constant); a red wash on a refused tile for 0.6 s
    and on the destination of a walk that can't reach its goal. Refusal texts at the cursor: "Can't get any closer",
    "Out of reach".
  - **Tests:** PlayerWalkTests (hold searches once, hold over the player stops, Force Move crosses lava a plain walk
    goes around, an entity walk touches and follows a moved chest, a destroyed one stops TargetGone, a ranged aim
    stops in range and sight and never in melee, an aim no tile allows is refused); MapWindowTests (a press opens an
    adjacent corpse, a far one is walked to by press and menu alike and Escape stops it, Shift on a chest opens
    nothing, a creature is walked up to, a hold follows the cursor and stops over the player, Walk here). Menu tests
    updated to the new rows.
  - **Fixes after the first in-game check (2026-12-17):**
    - A walk ends the frame the player stands where it stops (`PlayerWalk.StopIfArrived`, every `Flush`), not when the
      next step could be written, so opening a chest or swinging on arrival never waits on the last step's action lock.
    - A Blocking entity that can't move (no `MovementComponent`: shrines, chests, fixtures) on an explored tile is a
      wall to every search (`PathFixtures` in `PathRules`); creatures still aren't (Decision 8). Paths went through them,
      met them, and searched again, which read as walking through a shrine and as a 3x3 player aimed at a gap too narrow
      for it. A fixture on the only way ends the walk as near as it gets (ArrivedShort), not after a wait.
    - An armed shape laid around the player whatever is aimed (Adjacent at the caster: Power Attack) clicked out of its
      reach (its `AimRanges`, 1 for Adjacent) walks up to what was clicked, following the entity seen there, then
      swings; a shape covering only the player still uses at once (`TryGetWalkIntoRangeAt`, `MoveToUse(...,
      followedEntityId)`).
    - A Stagger or a hold in place no longer ends a walk: the player stands still until it ends, then walks on. Only a
      windup stops movement.
    - While armed, the tile under the cursor is washed even outside the targetable tiles and the hovered footprint.
    - A teleport ends the walk and drops the buffered command (`EntityTeleportedEvent`, published by
      `EntityTeleporter`).
    - **Second check:** a held press retargets only once the cursor has moved a drag's distance on screen
      (`UiInputController.TapThresholdPixels`) from where it went down: the camera following the player moved the map
      under a still cursor, so a click on a chest became a walk to the tile beside it and never opened it. A walk into
      range arrives in `NextStep`, once the player may act, not in `StopIfArrived`: arriving inside the step's lock
      left the confirm refused (`CanQueueAction` allows only 0.25 s of waiting), so the action stayed armed.
    - **Kept (Decision 9):** a 3x3 player clicking into the Example room plans through its door's dark, unexplored
      walls, bumps them and searches again. That is Option B working as chosen; a probe of the real starting area
      showed the room's walls unexplored beyond the player's light.
    - **What was pressed decides the hold** (as in Diablo-style games): a press on a container or creature keeps its
      walk until the button is let go, wherever the cursor goes; only a press on the ground steers with the cursor.
      Switching Admin Mode off homes the camera on the player, as Home does.
  - **Not done here:** the TODO's cursor text (Inspect, Force move, Open/Loot/Trade) is its own entry.

### Phase 5: a dodge toward the cursor

- The key of whichever slot holds a dodge dodges at once (Decision 12), WASD direction over the cursor. Dodge's WASD
  claim in `ActionTargetingController` and its arm path go.
- Tests: the step side for 1x1, 2x2 and 3x3 against the cursor on each side and corner; keys over cursor; refused in
  place; cancels a windup; stops and then resumes a held walk; a dodge bound to another slot behaves the same.
- In game: dodge a goblin's telegraphed windup by pointing away and pressing F; dodge with WASD held; dodge while
  holding the walk button; bind Dodge to another slot and dodge from there.
- **Built 2026-12-18.** A press of a dodge's slot -- or its double-click in the Actions window -- dodges at once
  (`ActionTargetingController.TryDodgeAtOnce`; nothing arms a dodge any more): toward the held WASD keys, combined (W
  and D is a diagonal, opposite keys cancel), else toward the tile under the pointer, which the controller now records
  whatever is armed. No key held and the pointer over a window rather than the map (the Dodge slot clicked) dodges in
  place. The cursor over the player with no key, or a step `CanStepToward` refuses,
  dodges in place and says "Can't dodge that way" at the cursor (`ActivationRefusalCursorText`, renamed from
  `PausedActivationCursorText`); held in place it dodges where it stands. Whatever was armed is disarmed. The keys a
  dodge stepped along are claimed that frame (`ClaimKeysOfThisFramesDodge`, replacing `TryClaimDodgeDirectionalKey`),
  so a fresh press isn't also a move that replaces it. Gone: `MapViewState.ArmedActionIsDodge`, the dodge's offered
  step tiles (`KeepDodgeStepTiles`) and the WASD hint letters. Cancelling a windup and pausing then resuming a held
  walk are the queued action's existing rules, not new code; their tests stand.

### Phase 6: the camera bound

- Right drag and Home removed from `MapWindow` outside Admin Mode, which keeps right-drag panning and snaps back when
  it turns off; the Workshop keeps panning.
- Tests: right drag moves nothing outside Admin Mode, and a right tap still opens the menu; the camera follows every
  step; turning Admin Mode off brings the camera back.
- In game: right-drag the map; open menus while walking; F12, pan, F12 again and the camera returns.
- **Built 2026-12-18.** `MapWindow` pans on a right drag only when it starts in Admin Mode (`_isPanning`, so a drag
  that outlives F12 still ends cleanly), and Home works only there; switching Admin Mode off homes the camera
  (`HomeCameraOnPlayer`, built with Phase 4's second-check fixes). Outside Admin Mode a right drag moves nothing and
  the camera always follows; a right tap's menu is unchanged. The Workshop's Map tab pans through its own code,
  untouched. Tests: a right drag outside Admin Mode moves nothing and the camera follows the next step; the panning,
  snapping and Home tests now run in Admin Mode.

### Phase 7: close

- After runs against `pre-pathing` and Phase 3's walking runs; fix anything measurable.
- Docs: IMPLEMENTATION-NOTES "Pathfinding and click-to-move" with the measurements; CLAUDE.md (the search, the rules
  and path costs, `PlayerCommands`' destination, the map's mouse bindings, walking into range, a dodge toward the
  cursor, the camera); TODO.md's "Grid pathfinding and navigation" trimmed to the NPC half, and any follow-ups (item
  labels on a key, smooth camera).
- **Built 2026-12-18.** Nothing measurable to fix (Release, seed 1, frames 600-3600, ms/frame):

  | Run | Result | Saved |
  |---|---|---|
  | A/B against `pre-pathing`, nobody walking, 5 runs a side | `EcsContext.Update` 1.233 against 1.255 (-1.8%), same world (0F5936A6D0B3D2CE); nothing flagged | ab-20261218-162957 |
  | Walking, headless, 5 runs | `EcsContext.Update` 1.237 (1.247 at Phase 3); worst frame 7.6-8.9 | 20261218-163047 |
  | Walking, windowed | `EcsContext.Update` 1.728, `Shell.Draw` 0.320, `Draw.Base.MapWindow` 0.234, `Update.Base.MapWindow` 0.015; worst frame 13.2 | 20261218-163403 |

  - A first 3-run A/B flagged `AuraSystem` (+11%); every row had moved about 10% with A's spread at 14%, and 5 runs a
    side showed nothing: the machine.
  - **The walking tour walks less than at Phase 3**: 2 walks and 6 searches, against 8 and 22. Since a Stagger stopped
    ending a walk (Phase 4's first check), seed 1's player stands staggered by a creature near the start for most of
    the range instead of starting the next walk. Its figures still compare; they cover fewer searches.
  - Docs: IMPLEMENTATION-NOTES "Pathfinding and click-to-move"; CLAUDE.md's "Pathfinding and click-to-move" section
    and `--benchmark-player-walk` among the benchmark flags; TODO.md's "Grid pathfinding and navigation" now the NPC
    half, "Camera dead zone" updated, and new "Smooth camera follow" and "Ground item labels on a held key".
  - Tests 5974/5974; the solution builds with 0 errors.


### Phase 8: the path drawn as a line

Asked 2026-12-18, after the in-game checks: the path's washes compete with every other tile highlight (targeting,
telegraphs, the container wash, the refused mark), so the walk gets a look of its own.
- **The path is a red line** from the centre of the player's footprint through the centre of each step still ahead
  (the middle of the footprint at that step, as the washes are placed today), one segment per step, replacing
  `AddWalkPathMarks`' washes. Drawn in the map's draw space through the projection (`ITileProjection`), so it follows
  3/4 and iso alike, after the terrain image and under what stands on it, as the ground marks are.
- **The destination is a red outline** around the footprint the walk ends on (the tile's projected edges, not a
  wash or an ellipse), replacing the destination ring.
- Kept: only on the layer shown and on explored tiles (a segment is drawn only when both of its ends are explored);
  the arrival label; the refused mark, whose wash differs enough from a line once the path no longer washes.
- Tests: the line's segments join the step centres in order and stop at the destination; nothing on unexplored
  tiles or another layer; the outline sits on the end footprint, 1x1 and 3x3.
- In game: walk across a room and through a doorway; a 3x3 player; walk into the dark; walk while targeting and
  while a telegraph is shown.
- **Built 2026-12-18.**
  - **Ground marks have a shape** (`MapGroundMarkShape`: Ring, the default, Outline and Line; `MapGroundMark.Line`
    and `Outline`). `MapRenderer` draws them all in the ground-mark pass, after the ground and before what stands.
  - **`MapGroundLines`** (Presentation) draws a line as a thin rotated rectangle between two `TileToScreen` points,
    run half its thickness past each end so joints and corners close. It draws an outline as the footprint's four
    ground corners, each moved half a thickness toward the centre. The thickness is 8% of a tile's smaller side,
    at least 2 px.
  - **The overlay** (`MapGameOverlay.AddWalkMarks`):
    - a line from the player's footprint through each step ahead, joining footprint centres (exact for even
      sizes), then the end footprint's outline;
    - a segment only where both of its ends are explored, the outline only once the end is. **Changed after a look
      the same day:** the line jumped where it left explored tiles, so it now runs the whole way, and a segment with
      an unexplored end, and the outline around an unexplored end, are drawn at half strength as a guess
      (`PlayerWalkPalette.GuessedPathLineColor`, `GuessedDestinationOutlineColor`).
    - The washes and the destination ring are gone. `PlayerWalkPalette`'s red is (220, 40, 40), the line at 85%.
  - **Tests:**
    - `WalkGroundMarksTests` (4): a 1x1 walk's lines and outline; a 3x3's joined lines and whole-footprint outline;
      into the dark, the whole line with guessed segments and the outline at half strength; another layer or no walk, nothing.
    - `MapRendererDrawRuleTests.GroundLinesAndOutlines_...`, in three camera settings: lines join footprint centres,
      an outline's edges lie on its footprint and meet, unlit, and under walls' tops and creatures.
    - `MapDrawRecording` now keeps a turned fill's start and end.
    - Results: Tests 5991/5991, Workshop.Tests 568/568, Analyzers.Tests 47/47; the solution builds with 0 errors.
  - **After the in-game check (2026-12-18): Shift makes the walk into range a Force Move.**
    - An armed click out of range with Shift held ignores every path cost on the way, then uses what is armed on
      arrival. Before this, the walk into range always paid path costs, and Shift did nothing on an armed click.
    - Threaded as `WalkToUse(..., isForceMove)` → `PlayerCommands.MoveToUse(..., isForceMove)` →
      `PlayerWalkTarget.ToAim(..., isForceMove)`.
    - Tests: `PlayerWalkTests` (a forced walk into range crosses lava a plain one goes around, and both stop where the
      aim is allowed) and `MapWindowTests` (an armed click without and with Shift).
  - **After comparing with other games (2026-12-18).** Decided:
    - **Modifiers.** Shift is "stand and attack", as in Diablo and Path of Exile: a Shift press walks nowhere, and an
      armed Shift-click never walks -- out of reach it marks a target in reach near the click in Target mode, else lands
      as far as reach goes toward the click (a spell at its
      maximum range toward the target). Force Move moves to Alt (Ctrl selects). Left Alt's mode switch now happens on
      release, and only for a tap: a press while it is held makes it that press's Force Move
      (`TargetingModeKeyInputHandler`). This replaces Decision 11's Shift row and the 2026-12-18 Shift entry above.
    - **Paused.** A walk is queued while paused (destination and path set, followed on unpause), replacing "a click is
      refused while paused"; a walk into range is still refused, as its use would be.
    - **Search.** A walk into range whose first search reaches no place the aim is allowed from tries once more, wider
      (`WideSearchMargin` 64, `WideNodeBudget` 32768), before it is refused Out of Reach; a walk to a tile or an entity
      never does, since a wall clicked would pay it every time. Equal-cost paths keep to the straight line
      (`IGridPathRules.StraightLineEnd`).
    - **Skipped:** path smoothing and the camera ease (both wait on the isometric overhaul's playtesting), a default
      action on a click (default attacks on hostiles and talking to the rest, later), waypoints. A setting to turn off
      walking into range and mouse button rebinding are on the Options menu TODO; work done ahead while paused is a
      High TODO (Global).
    - Tests: `PlayerWalkTests` (the wider search finds a way into range past the first one's margin; a walk to a wall
      searches once), `GridPathSearchTests`
      (open-ground paths within a tile of the line), `MapWindowTests` (a paused press queues the walk; Shift stands;
      an armed Shift-click lands at maximum range in both modes, or on a target in range near it in Target mode; Alt
      force-moves), `TargetingModeSwitchTests` (a held
      Alt switches on release, Alt through a press switches nothing).
## Answered questions

1. **What paths may know:** the player's knowledge, unexplored tiles assumed open and re-pathed as they are seen
   (Decision 9).
2. **Left click on a hostile:** walk until adjacent and stop. An armed action or item clicked on a target, entity or
   tile, walks into range to use it, and a ranged one never walks into melee (Decision 10). A bindable default attack
   with a race-driven default for the player is a High TODO.
3. **Dodge:** its key dodges at once toward the cursor, or the WASD direction when held. F is only the default; it
   rebinds like any action (Decision 12). Mouse buttons come later as hotbar slots (Low TODO "Mouse button hotbars":
   the middle and extra buttons, not left or right, using up the existing slot count).
4. **Path costs:** on terrain and auras, above neutral to avoid, below to seek, neutral being plain terrain with no
   effects; Force Move ignores both (Decision 4).
5. **Admin Mode's camera:** keeps right-drag panning (Decision 13).
6. **NPCs:** share the search; chasing and fleeing wait for a later plan (Decision 15).
7. **Modifiers:** as recommended, Shift named Force Move (Decision 11); WASD stays (Decision 16).
- **Re-pathing:** as recommended, and several walls or blockers found at once trigger one check (Decision 8).
- **Path preview:** the active path, with text at the destination for what arriving will do (Decision 14).
- **Equipment** (TODO "Equipment (Game)"): equipping a weapon replaces a bound racial default attack with the
  weapon's; unequipping replaces the weapon's bound actions and puts the racial default back.

## Sources

- [Diablo II controls (Battle.net classic guide)](https://classic.battle.net/diablo2exp/basics/controls.shtml)
- [Diablo III PC keyboard controls](https://www.magicgameworld.com/diablo-3-pc-keyboard-controls-guide/)
- [Diablo 3's secret Move key (PC Gamer)](https://pcgamer.com/diablo-3s-secret-move-key-saved-my-hardcore-monks-life-last-night)
- [How to force move and attack in place in Diablo 4 (Prima)](https://primagames.com/tips/how-to-attack-without-a-target-in-diablo-4)
- [Diablo 4 forums: Force Move / Hold Position not functioning correctly](https://us.forums.blizzard.com/en/d4/t/force-move-hold-position-not-functioning-correctly/25738)
- [Diablo 4 forums: directional evade with WASD](https://us.forums.blizzard.com/en/d4/t/d4-directional-evade-with-wasd/146083)
- [Path of Exile forum: attack in place and resuming movement](https://www.pathofexile.com/forum/view-thread/3831220)
- [Path of Exile forum: WASD and a Move-Only mouse button](https://jp.pathofexile.com/forum/view-thread/3618480)
- [Path of Exile 2 dodge roll (Mobalytics)](https://mobalytics.gg/poe-2/guides/dodge-roll)
- [Path of Exile 2 with WASD (PC Gamer)](https://pcgamer.com/games/rpg/playing-path-of-exile-2-with-wasd-makes-it-feel-like-a-true-action-game-and-ill-never-be-able-to-go-back-to-my-mouse)
- [Grim Dawn forums: stationary attack](https://forums.crateentertainment.com/t/idea-for-stationary-attack/40742)
- [Last Epoch forums: Shift casting / stand still](https://forum.lastepoch.com/t/shift-casting-stand-still/17119)
- [Last Epoch: WASD controls coming with Season 2 (Icy Veins)](https://www.icy-veins.com/last-epoch/news/wasd-controls-coming-to-last-epoch-with-season-2-launch/)
- [Torchlight II controls (StrategyWiki)](https://strategywiki.org/wiki/Torchlight_II/Controls)
