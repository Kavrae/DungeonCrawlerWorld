# Item piles and dropping

Landed 2026-11-07 to 2026-11-08 (replaced TODO.md "Dropping items on the ground").

- **A pile is an ordinary entity.** `ItemPile` (`Game/Blueprints/Objects/`) is a non-blocking (`NonBlockingKind.None`)
  container with no health and no stack limit (`ItemPileComponent`, `ContainerComponent`, `UnlimitedStackCountComponent`).
  So the loot window, Take/Take All and NPC looting all work on it unchanged. `ItemPileEndings` observes the
  stack and currency pools, and `ItemPileEndingSystem` destroys a pile the frame after it holds nothing. It is never marked
  looted (`LootCommands.MarkLooted` skips it), and the map draws it as a `MapDrawItemKind.FloorObject`: a living non-blocking
  entity that is neither Tiny nor Phasing, lying at its footprint like a corpse with no corpse marker.
- **A pile of one item is that item** (2026-12-25). While every stack is of one item and there is no
  Gold or Credits, the pile has the item's name and description, and its map sprite, else its icon ("Items drawn with a picture of
  their own on the map"), wherever a name or look shows.
  - **One question, read each time:** `ItemPileContents.TryGetOnlyItem`, never stored, so it can't fall out of step. Units that
    differ (a lit idol, a wand's charges) are still one item. A tome, which no
    catalog holds, is read from its stack's `Override`. Only a blueprint with `AppearanceFacet.ShowsOnlyItemHeld` is asked,
    so a chest holding one item is still a chest, and an entity's own name or sprite component still wins.
  - **What keeps a name on screen compares the item** (`EntityNaming.TryGetOnlyItemShown`): Inspection and an open loot window
    follow the contents.
  - **Size and place:** `MapEntityLayout` fits an item (`EntityVisualView.IsItem`) into `GroundItemTiles` (0.4) of a tile by its
    longer side, whatever its sprite's placement, in the tile's front corner, where it shows below the feet of whoever stands on
    it. The renderer and the pointer picker both ask it. With no sprite it is the glyph in the small map font.
  - **Any other pile is painted sacks,** centred and sized by its sprite's own `PixelsPerTile`. The loot badge over corpses and chests stays
    flat, being interface.
  - **No loot bag badge on any pile,** which would be as big as the item, and no count: the Left Alt labels give both.
  - **Credit:** `ActionSource.FromEntity` takes the build's one `EntityNaming` (`GameModuleContext.EntityNaming`), so a lit idol
    lying alone is credited by name. Credit is fixed when the aura is placed: a second item later doesn't change it, and an idol
    dropped into a pile of other things is credited as "Item Pile".
- **One drop rule, `ItemDrops`, for every way to drop.** It covers a menu Drop, a drag, onto the ground or into a container:
  - A corpse or a container on the tile takes the drop, on any of its footprint tiles, as long as its footprint touches the
    dropper's. Preference goes corpse, then container, then pile. A reserved corpse (`LootRights`) and a container with no
    room refuse.
  - A standing shop takes nothing itself (`IntoShop`): Presentation opens its trade with what was dropped (`ShopDrops`).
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
    paused, where a drop in reach still lands. A standing shop is walked to as a click on it walks (`MapWindow.OpenOrWalkToContainer`), following it if it moves.
  - An armed drop carries the drag ghost (`DragGhostContent`, at hotbar-slot size), and `ArmedDropHover` gives it a drag's
    green/red container wash and "Add". A menu option behaves exactly like its matching gesture.
  - A drag of the player's own goods held over the map for `ItemDetailsWindowController.PointerAwayGraceFrames` arms its
    drop (`DragDropArming`), which closes the inventory while the drag goes on. The drop is disarmed when the drag ends.
  - Cursor text is `DropCursorText`: "Drop", "Add", "Trade" over a shop, "Bind" or "Take and bind" over a hotbar slot, "Unbind" off
    one, or why the drop is refused (`DropRefusalText`). It hides only what it showed. A drag off a hotbar slot only unbinds: it names no inventory as its origin, so nothing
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
  a standing shop anywhere, which takes nothing itself, else a corpse, else a container, else a pile): `ItemDrops` drops through it and
  `IMapViewQuery.FindDropReceiverAt(tile)` hands its decision to Presentation's container wash and "Add", so what is lit
  is what is dropped into. Presentation never chooses the occupants it is asked about.
- **NPCs** (`NpcLooting`): a pile is a candidate with no loot rights and no looted mark. One it can take nothing from is
  passed over rather than counted as its decision, and waiting to retry reserved corpses never holds it off a pile.
- **Found along the way:** nothing repoints a hotkey slot when its stack leaves the inventory, by Give or by drop
  (`RepointAfterUnitMoved` runs only on activation and toggle paths). The slot keeps naming the stack, and works again if
  that stack comes back.
