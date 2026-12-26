# In Ground mode a wall stands for the floor beside it

- **In Ground mode a wall stands for the floor beside it** (2026-12-24). What can't be aimed
  at is Game's `TargetResolution.IsTargetableTile`: a wall, or off the map. The search distance is
  `MapViewState.TargetSearchDistanceTiles`.
  - **In reach near it:** the use lands on the nearest tile in reach, ties going to the one nearer the player.
  - **Out of reach:** the click walks into range of the nearest floor the player has a clear line to
    (`TargetResolution.NearestTargetableTile`), whatever the action's own aim rule is, so a wall never stands for a room
    behind it.
  - **Neither:** the confirm is refused with "Can't aim there", armed and unpaid.
  - **Not for a drop or a toggle being put down:** those follow the drop rule, on the tile pointed at (walked to when it is
    out of reach: "Item piles and dropping") or nowhere.
- **The player's aim shows only what they know** (2026-12-24), so aiming never gives away a wall or a creature.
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
