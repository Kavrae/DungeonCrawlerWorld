# Drag-drop resolution extracted into per-feature resolvers

`UiInputController.ResolveContentDrag` had grown a branch per drop-target-aware feature (plain
transfer, shop buy/sell, trade window). Replaced with `Presentation/Input/DragDrop/IDragDropResolver`
+ `DragDropContext`: each feature owns its own resolver (`TradeDragDropResolver`,
`ShopDragDropResolver`, `PlainInventoryDragDropResolver` as the always-claiming fallback), tried in a
fixed priority list (Trade -> Shop -> Plain) built once in `UiInputController`'s constructor --
`ResolveContentDrag` itself is back to gesture recognition + hit-testing + dispatch only. `TryResolve`
returning `true` means "this resolver owns the drag based on who the endpoints are," not "the
underlying action succeeded" -- an ineligible shop/trade drop is claimed-and-refused, never falls
through to a plain transfer. A future drop-target feature (Magic Menu, Equipment slots) adds its own
resolver to the list without `UiInputController` learning anything new. `UiInputControllerTests.cs`
needed no changes -- its 35 `Drag_*` tests drive the real `Update` input pipeline black-box.

The chain now sits inside `InventoryTransferDropHandler`, one of the `IContentDropHandler`s ("UIEngine: the window framework out of
Presentation").

## What can be dragged and where it can drop (2026-12-28)

Three different questions, each answered in one place. The handlers and resolvers stay split by feature, since they decide what a
drop *means*, which was never duplicated.

| Question | Answered by |
|---|---|
| What may this item ever do? | Game's `ItemRestrictions` (`CanLeaveOwner`, `CanBindToHotbar`) |
| Would this drop do anything? | The move or command the release calls: `StackMove`, `CurrencyMoves`, `ItemDropRefusals`, `HotkeyBindingCommands.CanBind...` |
| Is it worth picking up at all? | `ItemPickupRule`, built from the first two and the only game handler that implements `AllowsDragStart` |

**Where a new restriction goes:**

| A new restriction on | Goes in |
|---|---|
| An item, always (a quest item) | `ItemRestrictions`; every move, drop, sale, bind and pickup follows |
| A slot | `HotkeyBindingCommands.CanBind...` |
| A destination | That destination's `StackMove` or drop rule, never a handler |
| A new kind of payload | `ItemPickupRule`, and the handler for wherever it lands |

An equipped item will be a state of one stack, not of its definition: when equipment lands, the `ItemRestrictions` methods will need
the stack passed to them.

- **Why the payload carries no capabilities worked out at pickup.** They would be a second copy of answers the release asks for
  again, and could go stale: a drag over the map closes the inventory and the game goes on, so a stack can come into use mid-drag.
  Most answers also depend on the target (which slot, which shop, how much room), so every gate would still have to ask.
- **The pickup rule.** One stack is picked up when it can move away, or is the player's own and can be bound; several when every one
  can move away. "Can move away" is `CanLeaveOwner` and, with a shop open, `ShopView.TradesIn`; a stack in a trade column can always
  be taken back. `InventoryGridContent.ReasonNotToJoinOthers` asks the same, so what can be selected together can be dragged together.
  - So an item the open shop doesn't trade in can be dragged to the hotbar, and the shop and trade columns refuse it.
    `StackMoves.AddToTrade` must therefore check `TradesIn` itself: the pickup rule no longer keeps such an item out.
  - Splitting isn't a reason to pick something up, or loot boxes would be draggable only to split them.
- **A slot answers before anything is unbound.** `HotbarContent.WhySlotCannotHold` is behind the refusal cursor, the glow and
  `ResolveDroppedBinding`. A binding dragged onto a locked slot used to be cleared from its old slot, then refused by the new one.
- **Every refusal says why** at the cursor, in two to four words, all in `DropRefusalText`. A handler that refuses gives its reason
  through `IDropRefusalReason`, asked of whatever refuses, so the words can't disagree with the refusal. `DragDropArming` shows the
  first reason for a held drag and `ArmedDropHover` the one for an armed drop. The message has a black outline (`CursorTextContent`).
  - What isn't picked up at all says why once the press moves far enough to be a drag (`IContentDropHandler.OnDragStartRefused`,
    `PickupRefusalCursorText`), so a click on it says nothing.
  - Items and currency are refused where nothing takes a drop (the HUD, a details window) by `InventoryTransferDropHandler`. A drag off
    a hotbar slot isn't: it unbinds wherever it lands.
  - A part of a stack is refused over the inventory it came from, unless that is the player's own and it is one stack, since only
    those are split. Back on its own cell it is just let go of.
- **Something in another inventory dropped on a slot is taken and bound** (`StackMoves.TakeAndBind`), by the amount dragged; the slot
  is bound to the stack the units landed in, which may be one already held. If the slot can't hold it or there is no room, nothing
  is taken. A shop's item, or one in a trade column, is refused: it isn't the player's for the taking.
- **What the player puts down on a standing shop opens its trade** with that in their column (`IShopDrops`, `ShopDrops`): dragged or
  armed from a menu, items or currency. The shop opens as a click opens it, walking there first when out of reach, and nothing
  leaves the inventory until it is open. On the shop already open it joins that trade. What the trade wouldn't take is refused with
  the trade's own reason, before anything opens.
  - `ActionTargetingController.ShopDrops` is set after construction, since it opens windows through `MapWindow`, which is built on
    the controller.
