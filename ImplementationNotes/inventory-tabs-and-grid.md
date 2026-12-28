# Inventory tabs/search/sort/GridControl/Toggle

- Auto-generated per-category tabs (`InventoryTagQueries.GetItemCategoryCounts`): one per `Item.*` tag
  a held stack has, parents included (a potion is under Consumable and Potion), sorted by stack count
  then display name. Other tags (Self, Healing, Fire, Magic) are never tabs; see "Gameplay tags".
  `TabbedContent` supports scrollable, runtime-rebuildable tabs. User-reordering and a custom-tag
  trailing tab still open (see TODO.md).
- **One cell per stack, in every grid.** Units share a stack when they are interchangeable: the same item, an equal
  `Override` and the same cooldown (`InventoryActions`' `StackTemplate`). What a unit has of its own -- a wand's charges, a
  lit toggle, a cooldown -- is in those, so it is what keeps two stacks apart, and nothing else marks a stack as
  different, the player's junk mark aside (see "Junk"): a wand fired down to another stack's charges joins it. A cell therefore always has one `StackInstanceId`,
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
