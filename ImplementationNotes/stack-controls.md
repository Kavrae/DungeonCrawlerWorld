# Stack controls: all, half, one or an exact amount (2026-12-24)

Replaced TODO.md "Stack Controls and Partial Stacks" and "Context menu amount picker".

- **One scheme everywhere**, for items, Gold and Credits: every grid, trade column, currency row, item hotbar slot's menu and drop on the map.
  A drag off a hotbar slot only unbinds it, whichever keys are held.
  - A plain drag or a double-click moves all of it, Ctrl+drag half (rounded down), and Shift+drag asks where the drag ends.
    The keys are read at the press (`IContentDragSource.TryBeginContentDrag`), so letting go of one mid-drag changes nothing.
  - In a menu the verb opens All, Half, One and Choose. A single unit has no submenu: its verb moves it.
  - The currency row has no "Drop All", "Give All" or "Take All" for both currencies at once. The loot window's button and the
    map's "Take All" still take everything.
- **`TransferAmount`** (Whole, Half, or Exactly n) is resolved against what is held as the move is made, so asking for more than is
  left takes what there is, and one amount given for several stacks is taken from each on its own. It holds an int: a stack is at most 65,535 units, but a Gold balance isn't.
  - `InventoryActions.MoveUnits` is the one move between inventories, joining equal stacks where it lands, and
    `MoveTradeOfferUnits` the one for a trade column, whose hotkeys follow: a stack used up by joining another, and a part the
    player takes back, so a slot never stays on what goes to the shop. They replaced `TryTransferStack`, `TryLootStack` and
    `TryGiveOneUnit`.
  - `CurrencyActions.MoveCurrency` is the same for a currency. `TryTransfer` with an int stays all or nothing, for shop deals.
  - `ItemDrop` and `ShopDealStack` carry an amount.
- **A menu row and its drag are one `StackMove`** (Presentation), of one stack or several: what each holds, the most that can move,
  the price if any, and the action. `StackMoves` makes them for items and `CurrencyMoves` for currency. The menu shows it (`ToOption`), and a drag
  carries it out (`DragPayload.Carry`), so they limit, price and ask alike.
- **The prompt** is UIEngine's `NumberEntryPopup`, opened through `IAmountPrompt`: a menu window, so the game holds still. It knows
  nothing of items, and has closed by the time it hands the number over, so a drop that must walk can start.
- **Shift normally means "stand still"** for a drop on the map. A drag picked up with it spends it (`ActionTargetingController.SpendShift`),
  so that drop still walks there.
- **Split and combine** are for the player's own inventory only, since a move into any other joins equal stacks anyway.
  - `InventoryActions.SplitStack`, `CombineStacks` and `CombineEveryEqualStack` (the menu's Combine). Equal means the same item,
    `Override` and cooldown. The stack split and the stack dropped on keep their identity, and a used-up stack's hotkeys follow.
  - What releasing a drag there does is one answer, `StackRearrangements`, read by the cursor text, the refusal and the drop.
  - A stack in use (`InventoryQueries.IsStackInUse`) gives up no units to anything -- a split, a combine, a drop, a move to another
    inventory or trade column, a sale -- but others may join it. A dead holder is using nothing. A stack comes into use without its
    inventory changing, so whoever keeps a move's answer keeps `StacksInUse` with it (`RefusalInputs`, `ShopDealInputs`).
- **A trade deals in Gold alone.** Credits staged in it go back to their owners however it ends. Only Gold did before, which left
  staged Credits in the trade column's entity.
