# Shops

Builds on the Currency/container and loot currency work above.

- `ItemDefinition.Value` (Gold worth) + `Game/Modules/Shops/` (`ShopComponent`, `ShopActions.
  TryBuyFromShop`/`TrySellToShop`, check-then-commit). `Shop`/`PotionShop`/`GeneralShop`
  (`Game/Blueprints/Objects/`) composed via `CompositeBlueprint`, not inheritance -- same
  shell+stock-part shape `GoblinEngineerPart` established for race+class.
  `ShopWindow`/`ShopWindowController` (`Presentation/UI/Shops/`) mirror `SecondaryInventoryWindow`/
  `SecondaryInventoryWindowController` as a template, not a shared base -- a shop's summary/close
  behavior differs enough (no `LootedComponent`, drives `MapViewState.OpenShopEntityId` instead)
  that extending would have cost more than a focused sibling.
- Player can Give Gold to a shop, never Take it back (`CurrencyRowContent`/`UiInputController` both
  gate on `ShopComponent`). `InventoryGridContent.CellSize` bumped 24->36; a new `ShopItemStackCell`
  (`InventoryItemStackCell` un-sealed for this) swaps in while a shop is open, reusing
  `CellCompareState`'s existing grey-out/green-glow language for trade eligibility (tag + Gold)
  instead of Item Details Comparison.
- A completed purchase merges: `ShopActions.TryBuyFromShop` and a completed trade's shop column run
  `InventoryActions.MergeIntoEquivalentStack` on what the player receives, topping up an equivalent
  stack (same item, Override and cooldown, up to the player's cap) instead of
  leaving a second one. The stack merged into keeps its `StackInstanceId` (hotkeys stay
  bound) and `AcquiredSequence` (so topping up doesn't read as "New"). Staging into or out of the
  trade window never merges -- a staged stack needs its own id to move back.
