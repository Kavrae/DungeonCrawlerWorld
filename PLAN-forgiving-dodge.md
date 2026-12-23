# Plan: Forgiving dodge

**Status:** built 2026-12-23, every decision confirmed, awaiting the in-game checks. From TODO.md "Forgiving dodge".

## Goal

A dodge whose way is blocked turns one direction to either side before it gives up. Aiming south with south blocked, it
goes south-east or south-west, whichever the pointer leans toward, and never further round.

## Today

`ActionTargetingController.TryDodgeAtOnce` works out one direction, from the held movement keys or else the pointer's
tile (`DodgeFootprint.StepDirection`), and asks `PlayerCommands.CanStepToward`. If that is refused, the player dodges in
place and the cursor says "Can't dodge that way".

`StepDirection` reads only which side of the player the pointer's tile is on. A pointer ten tiles east and one south is
therefore a south-east dodge, though it points almost due east. That matters more once a dodge may turn (Decision 2).

## Decisions

### 1. At most one direction to either side

- The dodge tries its own direction, then its two neighbours among the eight. Nothing else is ever tried.

  | Aimed | May become |
  |---|---|
  | South | South-east or south-west |
  | South-east | South or east |

- With all three blocked it dodges in place and says so, as today.
- Each try is `CanStepToward`, so walls, occupants, footprint and corner rules are walking's. South-east past a blocked
  south therefore needs east open: in a one-tile corridor, a dodge at the end wall still stays in place.
- An unblocked dodge never turns.

### 2. The pointer's direction is the nearest of the eight

- `StepDirection` picks the direction closest in angle to the pointer's tile, measured from the nearest tile of the
  player's footprint. Ten east and one south becomes east.
- The eight tiles around the player still mean exactly themselves, so pointing at a neighbouring tile dodges onto it.
- **Why:** the turn is counted from this direction. Under today's rule that same pointer means south-east, which could
  turn to south, more than 80 degrees from where the player points.
- **Cost:** some unblocked dodges aimed from a distance change from diagonal to straight. For a 1x1 player these are
  the tiles more than about 2.4 times as far along one axis as the other.
- **Alternative:** leave `StepDirection` alone and change blocked dodges only.

### 3. The pointer's exact position picks the side tried first

- The side is where the pointer itself lies, not its tile's centre, relative to the line from the player's centre along
  the dodge's direction. The other side is tried if that one is blocked.
- Exactly on the line, the clockwise side is tried first, so the result is always the same.
- It is measured on the map's grid, not the screen, so both projections share one rule.

- **Hazards (added 2026-12-23):** when both sides are open and only one enters hazardous terrain (a floor whose path
  cost is above neutral), the safe side is taken whichever way the pointer leans. The aimed direction itself is never
  changed for a hazard, and a hazardous side is still taken when it is the only one open.

### 4. Held movement keys turn too

- Keys still choose the direction and still beat the pointer. If that way is blocked, the pointer only picks which side
  is tried first, by the same line as Decision 3.
- With the pointer off the map, the clockwise side is tried first.
- **Alternative:** keys stay strict and dodge in place when blocked. Then a creature or pillar in the way still wastes
  a dodge made with WASD, and two keys held diagonally into a wall don't slide along it.

### 5. Unchanged

- Pointer over the player with no key held, or over a window: in place, as today.
- Held in place (Paralysis): no step.
- The direction is chosen on the press. If the chosen tile fills before the dodge activates (a dodge can wait up to
  0.25 s), it is spent in place, as today.
- Walking doesn't turn. Only a dodge does.

## Build (one phase)

1. **The rule, in Game** (`Dodges`): `TryChooseStep`, given a direction, which side to try first and the "can step"
   test, returns the first open step of the three. "Enhanced dodges" and "NPCs dodge" call the same function later.
   - One turn of a step (x, y), with y down: clockwise is `(sign(x - y), sign(x + y))`, counter-clockwise is
     `(sign(x + y), sign(y - x))`.
2. **`PlayerCommands.TryGetDodgeStep`**: that rule over `CanStepToward`.
3. **`DodgeFootprint`** (Presentation):
   - `StepDirection` by nearest angle (Decision 2).
   - A new function for the side the pointer lies on, from the footprint's centre (Decision 3).
4. **`ActionTargetingController`**:
   - `UpdateHoveredTile` keeps the pointer's position in tiles (`TileMapCamera.TilePositionAt`) beside `_pointerTile`.
   - `TryDodgeAtOnce` calls `TryGetDodgeStep` where it calls `CanStepToward` now. `DodgeRefused` is raised only when all
     three are blocked. Claiming the held keys is unchanged.
5. **Docs**: IMPLEMENTATION-NOTES "A dodge goes on its key, never armed" and the doc comments of the members above. Point
   the TODO items "Enhanced dodges" and "NPCs dodge" at the shared rule, and delete "Forgiving dodge".

## Tests

- **Rule:** each of the eight directions has the right two neighbours; the asked side comes first, then the other; all
  three blocked refuses; an open direction never turns.
- **`DodgeFootprintTests`:** the existing cases hold for every footprint. Added: (10, 1) away is east, (2, 1) is
  south-east, and the pointer on each side of the line and exactly on it.
- **`ActionTargetingControllerDodgeTests`:**
  - South blocked, pointer slightly to each side within the same tile: south-east, south-west.
  - The leaning side blocked too: the other side.
  - A key into a wall: the pointer's side; clockwise with the pointer off the map.
  - A diagonal blocked by an occupant: the nearer straight direction.
  - The isometric projection gives the same grid step.
- **Rewritten:** `ADodgeIntoAWall_DodgesInPlace_AndSaysWhy` has one wall tile, which a dodge now goes round. It needs all
  three directions blocked. The corner-of-walls and 3x3 tests should pass unchanged, since their neighbours are blocked too.

## Check in game

- Stand against a long flat wall and point straight into it: all three tiles are wall, so the dodge stays in place and
  says so. Point diagonally into it: the dodge slides along the wall.
- Stand facing a single pillar or creature: the dodge passes it on the side the pointer leans to.
- The same with WASD held, moving the pointer from one side to the other.
- At the end of a one-tile corridor: in place, with the text.
- Point far away, almost due east, in the open: the dodge goes east.
- A dodge out of a goblin's telegraphed windup with another goblin in the way.
