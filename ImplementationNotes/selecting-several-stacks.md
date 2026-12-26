# Selecting several stacks in the item grids (2026-12-25)

Replaced TODO.md "Inventory, loot and shop grids: select several cells".

- **One selection in the game, in one inventory** (`ItemSelection`, on `MapViewState`: an entity and a UIEngine `ListSelection<uint>` of
  stack ids). A gesture in another inventory's grid starts a new one there, so an action never means stacks of two inventories. The
  Inventory window's tabs share it.
  - It ends when the window showing it closes. A stack that leaves the inventory leaves it, and one only partly moved, or left behind for
    want of room, stays selected.
  - A stack a tab or the search hides stays selected and is acted on. The count is shown ("4 selected, 1 hidden"), in the menu row too.
- **Gestures**, in reading order: click, Ctrl+click, Shift+click, Ctrl+Shift+click, and Ctrl+A (`SelectAllItemsInputHandler`) on the grid
  under the pointer, else the one showing the selection. A click with Ctrl or Shift held is never half of a double-click, for any
  control (`UiInputController.DispatchClick`).
- **Only a stack that could be dragged away can be selected with others** (`InventoryGridContent.ReasonNotToJoinOthers`), so never a loot
  box, nor, while a shop is open, what it doesn't trade in. Ctrl+click on one says why at the cursor, and ranges and Ctrl+A pass over it.
  Otherwise one loot box would make every action on Ctrl+A refuse.
- **An amount applies to each stack on its own**: Choose asks once, and 3 from stacks of 5 and 2 takes 3 and 2.
- **What each action does is Game's:**
  - Giving, taking and staging move what fits, in order (`InventoryActions.MoveStacks`, `MoveTradeOfferStacks`), refused only when nothing
    fits.
  - Buying and selling are one `ShopDeal`, all or nothing, priced together: ten potions in two stacks cost what ten in one do, so the
    total can differ from the prices on the cells.
  - A drop is one `ItemDrop` of kind `Stacks`: one pile, and from the air one hit and one action lock. One stack in use refuses them all,
    while one gone by the time a walk arrives is passed over.
- **One path for one stack and several.** `StackMoves` and the drag resolvers take a list, and one stack is a list of one. "Arm",
  "Compare", "Split" and "Combine" act on one stack, and are shown disabled with several selected.
- **A drag from a selected cell carries the whole selection.** From any other cell it selects only that one as it starts
  (`ItemSelection.BeginDrag`), so what glows is what is carried.
  - `DragPayload.SeveralStacks` leaves `ItemStackInstanceId` empty, so code that reads one stack can't mistake a set for it.
  - The ghost is the pressed cell's icon with "x4" in the top corner, and the units carried when that is only part of them.
  - A hotbar slot holds one stack and refuses several. Dropped back on the player's own grid, several do nothing.
- **The refusal cursor asks the move the release would make** (`InventoryTransferDropHandler.AreStacksRefused`, `DragPayload.CanCarry`), so
  a shop that can't afford the stacks, or one stack, now shows it. Valuing a deal is too slow for every frame with a large selection, so
  the answer is kept until something in `RefusalInputs` changes: the drag, its target, their inventories' versions or the open
  shop's `ShopDealInputs`. A new thing a move's refusal depends on that can change during a drag belongs there.
- **Escape or a right press cancels the drag itself** (`UiInputController.TryCancelContentDrag`), for every content drag, and does nothing
  else. It used to clear only the map's armed drop, and the release then dropped the item anyway.
