# Loot currency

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
