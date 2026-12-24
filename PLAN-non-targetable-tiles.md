# Plan: Non-targetable tiles in Ground mode

**Status:** Complete 2026-12-24, all four phases built and checked. Decisions 1-4 were confirmed 2026-12-24; Decision 5 was
added on request, and Decision 3 changed on request. From TODO.md "Non-targetable tiles in Ground mode" (the item that says "a wall is a valid Ground target").

## Goal

Aiming at a tile nothing can be aimed at does the nearest sensible thing, or says why not. The click, the hotbar re-press
and the hover preview always agree.

## Today

**Most of the TODO is already built**, and its description of the bug is out of date:

| TODO asks | Now |
|---|---|
| A wall isn't a valid target | Done. `TargetShapeResolver` refuses an aim or an end tile inside a wall, and `ResolveReachable` leaves walls out of the highlight |
| A wall falls back to the nearest targetable tile, for the click and the re-press alike | Done within reach: `TrySelectActivationTarget` takes the nearest aimable tile within `TargetSearchDistanceTiles` (2), ties to the one nearer the player |
| "Targetable" is Game's, shared by NPCs and the preview | Done: `TargetResolution.IsTargetableTile`/`IsAimable`, which NPCs, drops and `TargetingView` read |
| Off-map and unloaded cells | Done: `Map.BlocksSight` is true for them, and the camera gives no hovered tile there |
| Structures other than walls | Done: any structure that blocks movement counts. One that doesn't stays targetable, as open floor |
| Tiles behind a wall | Done: out of the highlight when the spec needs sight. A click walks to where it can be seen |
| Tiles a dodge can't step to | Done by the dodge's own rules (PLAN-forgiving-dodge.md) |
| Tiles an anchor can't occupy | Nothing to do: an anchor doesn't block, so only walls and off-map tiles refuse it |

**What is left**, found by reading the code (not yet reproduced in game):

1. **A wall out of reach does nothing, silently.** A click on open floor past the range walks into range and fires. A click
   on a wall there is refused by `TryGetWalkIntoRangeAt` and finds no fallback tile, so nothing happens or is said.
2. **An armed toggle item disagrees with its cursor over a wall.** `IsArmedConfirmRefused` asks about the hovered wall and
   shows the refusal cursor. The click asks about the fallback tile beside it, so the lantern is set down anyway. The
   documented rule is that this follows the Drop rule, which refuses a wall.
3. **A re-press past the range does nothing, silently,** where a click on the same tile walks into range.
4. **Aiming gives away unexplored walls.** The highlight leaves out a wall the player has never seen, and everything hidden
   behind it. The hover preview changes shape around it too.
5. **The preview washes the wall itself** when nothing in reach is near it (`MapGameOverlay.AddTargetingHighlights`), as if
   the wall would be hit.

## Decisions

### 1. A wall out of reach stands for the floor beside it

- A wall is replaced by a tile near it, then the click goes on by the usual rules.
- The order:
  1. The nearest tile that can be aimed at from here, within 2 tiles. It fires there, as today.
  2. Otherwise the nearest targetable tile within 2 that the player has a clear line to. It walks into range of that tile
     and fires there.
  3. Otherwise nothing: it stays armed and the cursor says "Can't aim there".
- **Why a clear line:** without it, a click on the far half of a two-thick wall would walk the player round into the next
  room.
- Ties go to the tile nearer the player, as today.
- Shift still never walks: it lands as far as reach goes toward the wall, as today.

### 2. A toggle set down follows the Drop rule exactly

- No fallback for a toggle item or a toggle action being placed: over a wall it is refused and stays armed, as a Drop is.
- **Alternative:** let both fall back. Rejected because a drag onto a wall is refused, and a menu option never gets rules
  of its own.

### 3. A single re-press is a click at the cursor; a double-tap uses it in place

- Changed at the user's request, 2026-12-24, after Phase 2 was checked. It first covered only Ground mode past the range,
  and left potions, melee swings and Target mode as they were.
- **A single re-press does exactly what a click at the cursor does,** for every action and item and in both modes, walking
  into range included. Over the player, a potion is drunk in Target mode and splashes in Ground mode.
- **A double-tap** (a re-press within the operating system's double-click time) never walks:
  - A melee swing swings where the player stands.
  - A potion is drunk, whatever the mode and wherever the cursor is.
  - Anything else lands as far as it reaches toward the cursor, as a Shift-click does.
- The first press of a pair is never held back, so a double-tap on a slot that was already armed acts as a click on its
  first press.
- With the cursor off the map or over a window there is no tile to click, so that re-press is unchanged: it swings, drinks
  or marks a target near the player, and does nothing for anything else aimed in Ground mode.

### 4. The substitute is Game's rule

- `TargetResolution` gains the walk's half of Decision 1, a search for the nearest targetable tile in a clear line, exposed
  through `TargetingView`. The search distance stays Presentation's and is passed in.
- It applies in Ground mode. In Target mode a click on a wall keeps looking for a target near it, as today.
- NPCs don't call it: they aim at creatures, and `IsAimable` already refuses walls for them.

### 5. Aiming shows only walls the player has explored

- Added at the user's request, 2026-12-24. An unexplored tile counts as open for the highlight, the hover preview and the
  fallback, as it already does for walking (`IExploredTiles`). Off the map still counts as closed.
- What lands is still worked out from the real walls. Only what is shown before the confirm changes.
- **A confirm that an unseen wall stops is refused:** it stays armed, nothing is paid, and the cursor says "Can't aim
  there". The player learns of the wall only by trying to aim there.
- **Alternative:** let it fire and hit the unseen wall, at full cost. Rejected for now, since nothing would show why it
  landed nowhere.
- NPCs keep reading the real walls. In Admin Mode, where the map shows everything, the player's aim does too.

## Out of scope

- **How a blocked aim looks** (shadowed tiles, why a path stopped): TODO "Targeting indicator improvements".
- **The search distance as a setting:** TODO "Player setting for the target search distance".

## Phases

### Phase 1: Walls out of reach, and the toggle's cursor

- **Game:** `TargetResolution.NearestTargetableTile(casterEntityId, tile, maximumDistance)`: `IsTargetableTile`, a clear line
  from the caster's footprint (`LineOfSight.IsVisibleFromFootprint` over `AimWalls`), nearest first, ties nearer the caster.
  Only the tiles within that distance are tested. `TargetingView` passes it on.
- **`ActionTargetingController`:**
  - `TryGetWalkIntoRangeAt` puts the substitute in the wall's place instead of returning false. The in-reach check still
    comes first, so a wall beside a tile in reach fires at once.
  - `TrySelectActivationTarget` skips the fallback for a toggle being placed (`TryGetToggleDrop`,
    `IsToggleActionPlacement`), so the click agrees with `IsArmedConfirmRefused`.
  - A confirm on a wall with no substitute says "Can't aim there" through the event `ActivationRefusalCursorText` already
    shows. `LayerRefused` then covers more than layers, so it is renamed `AimRefused`.
- **`MapGameOverlay`:** the extra wash goes on the substitute tile, and nothing is washed when there is none. The controller
  works it out once per hovered tile, not per frame.
- **Tests:**
  - `TargetResolutionTests`: nearest tile; the tie; a two-thick wall gives the near side or nothing; off the map; a large
    caster; a caster aiming at another layer.
  - `MapWindowTests`: a wall past the range walks and fires on the floor beside it; a wall within reach still fires at once;
    a wall with no substitute stays armed and says why; Shift on a far wall doesn't walk.
  - `ToggleItemPresentationTests`: over a wall beside the player, the refusal cursor and the click agree, for a toggle item
    and a toggle action.
- **Check in game:**
  1. Arm Fireball in Ground mode and click a wall in range: it lands on your side of the wall.
  2. Click a wall across the room, out of range: you walk, then it lands beside that wall. The floor beside it is washed, not
     the wall.
  3. Click deep inside thick rock: nothing fires, it stays armed, and the cursor says "Can't aim there".
  4. Arm a Lantern in Ground mode beside a wall: over the wall the cursor refuses, and a click does nothing.
  5. Shift-click a far wall: it fires from where you stand.

### Phase 2: The re-press walks into range

- Split `TryGetWalkIntoRangeAt` into the pointer lookup and a tile-based half that both inputs call.
- `ActionTargetingController` can't start a walk itself. The re-press raises a request that `MapWindow` answers with the same
  code its click runs (`WalkToUse`, then `DisarmIfArmed`), moved out of `OnContentClickAction` into one method.
- Both modes, and never for a drop or a toggle being placed.
- Shift doesn't hold a re-press in place, because Shift with a key names a different hotbar slot. Alt makes the walk a Force
  Move, as with a click.
- **Tests:** a re-press past the range walks, carries what was armed and disarms it; the same over a far wall; the hotbar
  slot clicked with the mouse still does nothing, since the cursor is off the map; paused, it is refused as a click is; a
  click and a single press give the same result for a ranged action, a swing and a potion, in both modes; a double-tap of
  each stays in place.
- **Check in game:**
  1. Arm Fireball in Ground mode, point past its range and press its key again: you walk into range and it fires.
  2. Arm a potion, wait a second and press its key with the cursor on a tile in reach: it splashes there in Ground mode.
  3. The same with the cursor over the player: drunk in Target mode, a splash in Ground mode.
  4. Double-tap a potion's key with the cursor anywhere: you drink it, in either mode.
  5. Arm a melee swing, wait a second and press again pointing at a far enemy: you walk up and swing. Double-tap it: you
     swing where you stand.

### Phase 3: Unexplored walls stay hidden

- **Game:** `KnownWalls`, the walls the player knows, as an `ISightBlockers` over the real ones: a wall blocks only once
  explored, while Earth Sense feels it, or in Admin Mode, which is when the map draws it. Its version changes with the walls
  and with what is known, so the cached highlight and preview follow.
- A second `TargetResolution` over them (`GameModuleContext.PlayerAimResolution`) answers `TargetingView` for what is shown to
  the player: `ResolveReachable`, the preview's `Resolve`, `IsAimable`, `IsTargetableTile` and `NearestTargetableTile`.
  Activations, windups, NPCs and walks into range keep the real walls.
- The confirm asks the real walls once (`TargetingView.IsStoppedByUnseenWall`), and refuses as in Decision 5. Only the aim is
  asked: a shape an unseen wall merely cuts short still lands. A walk into range already searches with the real walls.
- **Added on request, 2026-12-24:** a projectile's preview also passes through creatures the player can't see or sense, so it
  doesn't give one away (`TargetResolution`'s `pathsMeetOnlyWhatIsSeen`, on for `PlayerAimResolution` alone). The shot itself
  still hits them. Dropping and putting a toggle down keep the real walls: they reach only the tiles beside the player,
  which are always seen.
- **Tests:** an unexplored wall stays in the highlight, and so does the floor behind it; exploring it removes both; the
  preview's shape matches; a confirm onto it is refused, unpaid and still armed; an NPC's aim is unchanged; Admin Mode.
- **Check in game:** stand near a dark, unexplored room and arm a ranged spell. The highlight is an unbroken circle over the
  dark. Click where a wall turns out to be: nothing is spent and the cursor says why. Light it up: the wall leaves the
  highlight.

### Phase 4: Documentation

- IMPLEMENTATION-NOTES: the activation-selection paragraph ("Ground mode never searches ... a wall excepted") and the armed
  part of "Pathfinding and click-to-move". Its toggle paragraph already states Decision 2's rule.
- CLAUDE.md: one line under Targeting for the substitute tile.
- Delete the TODO item.
