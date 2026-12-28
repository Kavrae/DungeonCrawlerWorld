# UI consistency: one path for every input (2026-11-10)

**Rule: whenever several inputs can do an action, they share one path and one result.** A gesture (click, double-click,
drag, hotkey) calls exactly what its menu option calls, and the option's Enabled is that path's own "can I" answer --
never a copy. A menu option that can't be taken now is shown disabled, not left out.

- **Double-click is the engine's** (`UiInputController.DispatchClick`): a click records the element that handled it; a
  second click within the OS double-click time, on that element or a descendant, is first offered as a double-click
  (`Element.HandleDoubleClick` -> `OnContentDoubleClickAction(Point)`, the `DoubleClicked` event its default) from the
  element under the cursor up to the first click's handler, and is a plain click when nothing takes it. The first click
  is never held back, so a double-clickable element's single click must be harmless as half of one. A double-click ends
  the pair, and a click with Ctrl or Shift held is never part of one: it changes a selection. `ListView` rows and the map use the position; the old opt-in (`WantsDoubleClickDetection`, `RaiseClicked`)
  and ListView's own timer are gone.
- **What a double-click does:** the map opens the topmost container on the tile the first click selected (never after a
  click that confirmed an armed activation); a notification category badge opens them all (its menu's Open All); a stack
  moves whole while a loot window is open (Take / Give) or buys or sells whole while a shop is open, in
  place of arming; a trade column's stack leaves the trade; otherwise the player's stack arms (or opens loot boxes).
- **Reaching a container is Game's** (`Game.Modules.Containers.ContainerAccess`): which window an entity's items open in
  (`ContainerWindowKind`: a dead entity's loot, a standing shop's shop, a container's loot) and why the player can't
  reach them (`ContainerAccessRefusal`: footprints not touching, loot reserved). `ItemDrops` asks it for dropping into a
  container and `MapViewQuery.GetInteraction` hands it to Presentation (`EntityInteractionView`: also `IsContainer` and
  `HoldsAnything`). `MapWindow.TryOpenContainer` and `TryTakeAll` are the map's one path for each option and gesture.
  Admin Mode's override of loot reservations stays Presentation's (`MapWindow.AllowsAccess`).
- **Take All is one command** (`LootCommands.TakeAll`: mark looted, every stack, all currency): the loot window's button
  and the map's menu option on a chest or pile (not a corpse), disabled when it holds nothing or is out of reach. The loot window's
  currency Take is disabled when there's nothing to take.
- **Every shop trade is a deal** (`Game.Modules.Shops.ShopDeals`): each side's stacks and Gold from a holder (the player
  or shop, or a trade offer entity), valued at the shop's stock-aware bulk prices (same-item stacks together, the shop's
  staged stacks counted as its stock), refused by one rule (`ShopDealRefusal`: not a shop, stack missing, not accepted,
  sell cap, no room, Gold missing, offer too low) and completed all or nothing. A direct buy or sale is a deal of one stack or
  several (`ShopDeals.Purchase`/`Sale`); the trade window's values, Complete and
  Balance Offer read the deal (`TradeWindow.BuildDeal`). Every completed deal, a direct buy or sale
  included, is announced once with both sides' values, the player's Gold and whether the shop's side was empty
  (`ShopDealCompletedEvent`, by `ShopCommands.TryCompleteDeal`); Gold given outright to a shop -- the currency row's Give,
  a currency drag (`ShopCommands.TryGiveCurrencyToShop`) -- is announced the same way, as a deal whose shop side is
  empty. "Scammed" unlocks on the first deal where the shop gave something but less than the player's side was worth,
  "Angel Investor" on the first that gave the shop Gold for nothing (Gold given outright among them) -- never both from
  one deal. Buy and Sell offer the amounts the deal rule takes
  (`ShopCommands.GetPurchaseLimit`/`GetSaleLimit`).
- **Gold staged in a trade is still its owner's.** A direct buy or sale counts it, and pays from the payer's own Gold first and their
  trade column for the rest (`ShopDealSide.StagedGoldEntityId`). The shell binds the two columns once
  (`ShopCommands.WithTradeOffers`), and everything in Presentation uses that `ShopCommands`; the session's own knows no columns.
- **What a shop cell shows is the deal rule's answer** (`InventoryItemStackCell.DealableQuantity`):
  - All of the stack: as usual. None: the cell is grey. Part: a card reads "10/50" and "50/250G", the wholes in grey, and an icon's
    count is grey, since "123/999" can't be read at 36 pixels. Both prices are the rule's, because each unit has its own.
  - It only informs. A plain drag or double-click still means the whole stack, and asks the rule itself (`StackMoves`).
  - A trade column's cell is grey only when the item itself stops the trade (the shop is at its cap, say), never for Gold: goods may be
    paying. The shop's column never is, and staging still asks only whether the shop trades in the item (`ShopView.TradesIn`; the cell's `CanStageInTrade`).
  - It is worked out for the whole grid when `ShopDealInputs` changes (the open shop and its prices for this player, the inventories'
    versions, each side's Gold), prices and stock colours included, which used to go stale while the shop's stock was staged.
    New cells always ask. A new thing a deal depends on belongs in `ShopDealInputs`, which the drag's refusal reads too.
  - Cost: about 1 ms in Release for 200 stacks that can each be dealt only in part. Two things made it 8 ms: a refusal valued its stacks
    twice (now `ShopDeals.PurchaseRefusal`/`SaleRefusal`, once), and `ShopStockPricing.GetTotalStock` read each stack's
    `ItemDefinitionId`, which takes a lock. **A loop over stacks compares `ItemId`.**
- **Arming goes through the action lock** everywhere, as a hotbar press always did: only the confirm waits on it. The
  inventory grid no longer reads the lock.
- **One set of words** (`ActivationMenuLabels`): "Arm"; on the armed hotbar slot, what its press does -- "Drink" (a
  potion), "Cast" (a spell or scroll), "Activate" (a wand, anything else); "Turn on"/"Turn off" for a toggle.
- **Toggles in Ground mode are armed before turning on** (`ToggleArming`), actions and items alike, since that puts
  something on a tile; Target mode and turning off happen at once. A toggle *item* turned on in Ground mode is aimed as a
  Drop of one unit (`ActionTargetingController.TryGetArmedToggleDrop`: the drop's targeting and refusal, cursor text,
  container wash and ghost through `AimedDrop`), and Game lights the unit and drops it on the aimed tile through the drop
  rule (`ToggleItemGroundPlacement`, Inventory's seam, filled by ItemPiles' `ItemDropGroundPlacer` over `ItemDrops`).
  Whoever holds a lit unit holds its effects, so the pile radiates its aura and owes its upkeep -- a toggle with upkeep
  goes out the first time a pile can't pay. A refused drop leaves it lit and carried. Design B of the two considered:
  anchoring the aura while the item stayed carried was rejected, since it leaves the item in the pack while it works
  elsewhere and needs a placement state every transfer must carry.
- **Turning a toggle off behind an open menu happens at once** (2026-12-24). "Turn off" in the inventory seemed not to
  refresh the cell. The cell was right: the use was queued, an open menu window holds the simulation, and so the item stayed
  lit until the window closed (or for good, when the action lock had more than the buffer's 0.25 s left). Drops had the same
  problem. While `UiLayerStack.IsMenuModeActive`, `ActionTargetingController` calls `PlayerCommands.TryTurnOffAtOnce`, for
  items and actions, from a grid or a hotbar slot. It goes through the activation systems' own uses
  (`Toggles.TryTurnOffAtOnce`, `IToggleTurnOff`, `Activations.TryTurnOffAtOnce`), so it starts the cooldown, publishes
  `ActivationUsedEvent` and moves the pressed slot as ever, but neither waits for the action lock nor sets it. A cooldown
  still running refuses it, and doesn't run down while the menu is open. With no menu open a turn-off is queued and timed as
  before; turning on closes the windows and is queued.
