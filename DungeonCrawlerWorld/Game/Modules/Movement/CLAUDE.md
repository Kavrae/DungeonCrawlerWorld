# Pathfinding, the walk and the movement cooldown (IMPLEMENTATION-NOTES "Pathfinding and click-to-move")

What the mouse does on the map is in `DungeonCrawlerWorld/Presentation/CLAUDE.md`.

- **A path is the step rule repeated.** The search is `Engine.Tiles.GridPathSearch`, A* by an `IGridPathRules`
  struct over a `GridPathArea`, allocating nothing once warm. The rules are Game's (`Game.Modules.Movement.Pathing`):
  - `PathRules` allows exactly `MovementCandidates.CanStep`'s steps, reading only the tiles a step enters.
  - The walker knows what the player has explored (`IExploredTiles`); an unexplored tile is open.
  - A fixture that can't move is a wall, and a creature isn't.
  - `PathGoal` is `Covering`, `Touching` or `AimingAt`. `AimingAt` is the rule `TargetResolution.IsAimable` reads,
    so a walk into range never stops where the confirm would refuse.
  - Never add a second step rule or a second aim rule for paths.
- **Path cost is content**: `"pc"` on terrain and auras (`PathCosts`: 0.25 to 64, 1 neutral, above 1 to avoid, below
  to seek). A tile costs its floor times its field auras (`PathCostReader`). A footprint pays its costliest tile, or
  its cheapest when none is above neutral. Force Move ignores costs.
- **The player's walk is `PlayerWalk`**, owned by `PlayerCommands`, the one writer of the player's turn, and read outside Game only through `GameViews.PlayerWalk` (`IPlayerWalkView`; what a walk into range follows is Game's, `PlayerWalk.CreatureToFollow`):
  - **Targets.** `MoveTo`, `MoveToEntity`, `MoveToUse` and `HoldWalkTo` start or steer it. `Flush` writes its steps as
    a held WASD step would. The destination is `MovementComponent.TargetMapPosition`. A walk started while paused is queued: its destination and path are set and the player follows them once the game runs (a walk into range is refused while paused, as a confirm is).
  - **Re-pathing.** A change marks the walk stale and it searches at most once before the next step. A walk into range whose first search reaches no place the aim is allowed from tries once more over a wider area (`WideSearchMargin`, `WideNodeBudget`) before it is refused Out of Reach; a walk to a tile or an entity never does. Equal-cost paths keep to the straight line (`IGridPathRules.StraightLineEnd`).
  - **Ends.** WASD, a new walk, Escape, a teleport, death, its target gone and its way blocked end it. **No use does**: it goes on by the movement cooldown, and after a dodge by a new path to the same destination. A Stagger only pauses it.
- **Movement has its own cooldown** (`MovementCooldown`, on `MovementComponent`, the only code that reads or writes it; IMPLEMENTATION-NOTES "Movement on its own cooldown"): the two timers are independent. A step or dodge never waits for the action lock, and no use waits for a step or a dodge's cooldown; a dodge goes at once and adds a step's length to what is left (`"mc"`), waiting only for another dodge's. Only a windup holds both: steps through the frame it resolves on, by a deadline of its own (`HeldByWindupUntilFrame`).
