# Plan: Select several cells in the item grids

**Status:** decisions settled 2026-12-25 (the four answers are at the end). Complete 2026-12-25: every phase built and checked, and written up in IMPLEMENTATION-NOTES "Selecting several stacks in the item grids". From TODO.md "Inventory, loot and shop
grids: select several cells".

## Goal

The player can select several stacks in any item grid and give, take, sell, buy, stage or drop them in one gesture, by menu or by
drag, whole or in part. A sale is one deal, and a drop on the ground is one pile.

## Today

- **One stack is selected at a time, across every window**: `MapViewState.SelectedItemStackInstanceId`. A click sets it, closing the
  Inventory window clears it, and the hotbar glows the slot holding it. Nothing acts on it.
- **Item Details follows the hover, not the selection.** The TODO's question about which cell it shows no longer applies.
- **Most rules already take several stacks, or nearly do:**

| Action | Rule | Several stacks today |
|---|---|---|
| Sell, buy | `ShopDeal` | Yes: a side lists stacks, prices equal items together and is announced once. Only `Purchase` and `Sale` are limited to one |
| Take, give | `InventoryActions.MoveUnits` | Only everything at once, `LootEveryStack` (Take All) |
| Stage in a trade | `MoveTradeOfferUnits` | One at a time |
| Drop | `ItemDrops`, `ItemDrop` | One stack or one currency. A pile holds any number |

- **`ListSelection<TItem>` holds no list.** It is given the display order at each gesture, so a wrapping grid can use it unchanged.
- **Three things in the way:**
  - Two quick Ctrl+clicks on a cell count as a double-click, which would sell or arm the stack.
  - Clicking a cell gives it no keyboard focus, so Ctrl+A wouldn't reach the grid.
  - `ShopDeals.ValueSide` looks up every earlier stack for each stack. That is fine for a trade column's 20, but not for a whole
    inventory checked every frame of a drag.

## Decisions

### 1. The gestures

| Gesture | Effect |
|---|---|
| Click | Selects only that cell |
| Ctrl+click | Adds or removes that cell |
| Shift+click | Selects the range from the last cell clicked, in reading order |
| Ctrl+Shift+click | Adds that range |
| Ctrl+A | Selects every listed cell of the grid under the pointer, else of the grid holding the selection |
| Right-click | On a selected cell, keeps the selection; on any other, selects only it. Then the menu opens |
| Click on empty grid space | Selects nothing |

- **A click with Ctrl or Shift held is never half of a double-click.** This becomes a rule in `UiInputController`, for every control.
- A plain double-click still moves or arms one stack, because its first click selects only that stack.
- Ctrl+A is an input handler that asks the hovered element, as the hotbar's keys do. While the search box has focus it selects
  the text there.
- Escape still closes the window, which ends the selection.

### 2. One selection, in one inventory

- There is one selection in the game, as now, and it belongs to one inventory. A click in another window's grid starts a new one, so
  "Sell" and "Buy" never mean two sets at once.
- The tabs of the Inventory window share it. It ends when its window closes.
- `ItemSelection` (Presentation) holds the inventory's entity and a `ListSelection<uint>` of stack ids. It replaces
  `SelectedItemStackInstanceId`.
- A stack that leaves the inventory leaves the selection. A moved stack therefore no longer glows in the window it went to.

### 3. Only a cell that could be dragged away can join others

- Loot boxes never join, since they can't leave their owner. While a shop is open, neither does an item it doesn't trade in.
  Both can still be selected alone.
- Ranges and Ctrl+A pass over them. Ctrl+click on one changes nothing, and the cursor says why.
- Without this, one loot box in the "All" tab would make every action on Ctrl+A refuse.

### 4. Hidden cells stay selected, and count

- A cell hidden by a tab or the search stays selected, as in the Workshop, and actions include it.
- The toolbar's "12 items" becomes "4 selected, 1 hidden" while several are selected, and the menu row says so too. The loot and shop
  windows show the count in their header line.

### 5. What each action does with several

- **An amount applies to each stack on its own**, up to what that stack holds:

| Amount | From each stack | From a stack of 5 and a stack of 2 |
|---|---|---|
| All | All of it | 5 and 2 |
| Half | Half, rounded down; a single unit is taken whole, as Ctrl+drag does today | 2 and 1 |
| One | One | 1 and 1 |
| Choose | The chosen number, or all of a stack holding fewer | Choosing 3: 3 and 2 |

- **Choose asks once**, for the number taken from each stack. It goes up to the largest selected stack, and a line under it says what
  that comes to: "5 units from 2 stacks", with the total price in a shop.
- **Sell and buy are one deal, all or nothing.** The total is what the deal rule says, so it can differ from the sum of the prices on the
  cells: ten potions in two stacks are priced as ten. Choose goes only as high as the buyer can afford, as it does for one stack.
- **Give, take, stage and drop into a container move what fits**, in reading order, then hidden cells. This is what one stack and Take
  All already do. It is refused only when nothing fits.
- **Drop on the ground is one drop**: one pile, and from the air one hit and one action lock.
  - If one stack is being used, the whole drop is refused.
  - If a stack has gone by the time a walk arrives, the rest are dropped.
- **A stack still in the inventory afterwards stays selected**, whether it didn't fit or only part of it was taken.

### 6. The menu

- Right-clicking a selected cell while several are selected names the count in each action: "Give 4 stacks", "Sell 4 stacks",
  "Drop 4 stacks (1 hidden)".
- Each opens the same submenu as one stack: All, Half, One and Choose. In a shop each shows the deal's price, "All - 120G". When every
  selected stack is a single unit there is no submenu, and the row acts at once with the price on it.
- "Arm", "Compare", "Split" and "Combine" act on one stack. They are shown disabled where the clicked cell would offer them.
- A refused action or amount is shown disabled, as now.

### 7. The drag

- A drag from a selected cell carries the whole selection. A drag from any other cell selects only that one as it starts, so what
  glows is what is carried.
- **Ctrl and Shift mean what they do for one stack**: Ctrl takes half of each, and Shift asks once where the drag ends. Pressing Ctrl on a
  selected cell and dragging doesn't unselect it, because a cell is only added or removed when the click completes.
- The ghost is the dragged cell's icon with the number of stacks, "x4", in the top corner. The amount keeps its place and meaning: the
  units carried when it is only part of them, "?" while still to be asked. Ctrl left held from the last Ctrl+click therefore shows
  before the drop.
- The refusal cursor covers the set and the amount as a whole: a shop that can't afford it, a full container, a corpse reserved for
  someone else.
  - Today a shop's refusal shows no cursor, even for one stack: the release does nothing. Both cases are fixed.
- Refused on a hotbar slot, which holds one stack. On the player's own grid it does nothing.

### 8. One path for one stack and several

- `TransferAmount` gains `Half`, and stays a rule resolved against each stack as the move is made. `Exactly` already takes what is
  there from a smaller stack, so Choose needs nothing new. The menu and Ctrl+drag use `Half` for one stack too, in place of a number
  worked out beforehand.
- `StackMoves` and the drag resolvers take a list of stacks, and one stack is a list of one. `StackMove` holds the quantity of each stack
  and works out every row, limit and price from the amount, so one stack and several share its submenu and its prompt.
- The menu and the drag therefore still build the same move, and the trade window's table of who may drag where isn't copied.
- `ItemDrop` gains a kind that carries several stacks and one amount, so arming, walking, falling and the container highlight need no
  rules of their own.
- `DragPayload` carries a set in a field of its own and leaves `ItemStackInstanceId` empty, so code that reads one stack can't
  mistake a set for it.

## Phases

Each ends with the tests passing and a stop for your check.

### Phase 1: the rules in Game

- `TransferAmount.Half`.
- `InventoryActions.MoveStacks` and its trade form, each with an amount, with their commands. `LootEveryStack` uses it.
- `ShopDeals.Purchase` and `Sale` for several stacks and an amount, and the most that can be afforded from each. `ValueSide` looks each
  stack up once.
- `ItemDrop` for several stacks and an amount, through `ItemDrops`, `ItemDropRefusals` and the fall.

Check in game (nothing new to see, so these are for regressions):
- Take All, a direct sale, a trade with several stacks, and a drop on the ground and into a chest work as before.
- Half and Choose of one stack, by menu and by drag, work as before.

### Phase 2: selecting, and the menu

- `ItemSelection`, the gestures in `InventoryGridContent`, the double-click rule, Ctrl+A and the counts.
- `StackMoves` and `StackMove` for several, the submenus and the one prompt. A drag still carries one stack until Phase 3.

Check in game:
- Ctrl+click three potions, then "Drop > All": one pile holds all three.
- Select a stack of 5 and a stack of 2, then "Drop > Choose" and 3: the pile holds 3 and 2, and 2 of the first stack stay. (Aiming a
  drop closes the item windows, which ends the selection.)
- With a chest open, "Give > Choose" and 3 on the same two: the chest gets 3 and 2, and the first stack's 2 stay selected.
- The same two with "Half": 2 and 1 are dropped.
- Select four stacks beside a shop: "Sell 4 stacks > All" shows one price, and that is the Gold you receive.
- "Sell > Choose" there: the total follows the number typed, and it goes no higher than the shop can pay for.
- Ctrl+click the same cell twice quickly: it is added and removed, and nothing is sold or armed.
- Select items, then search: the toolbar counts the hidden ones, and they are still selected when the search is cleared.
- Ctrl+A with a loot box in the inventory: everything but the loot box is selected.
- Click a cell in the loot window: the inventory's selection ends.

### Phase 3: dragging

- The payload, the resolvers, `MapDropHandler`, `DragDropArming`, the ghost, and the refusal cursor over a shop.
- The shop's refusal is recalculated only when either inventory, the Gold or the selection changes, not every frame.

Check in game:
- Drag four selected stacks into a chest with room for two: two move, and two stay selected.
- Drag four onto the ground out of reach: you walk there and drop one pile.
- Drag four onto a shop that can't afford them: the refusal cursor shows, and nothing moves.
- Drag an unselected cell while others are selected: only that one moves.
- Ctrl+drag three selected stacks: the ghost shows "x3" and the units, and half of each moves.
- Shift+drag a stack of 5 and a stack of 2 into a chest and choose 3: 3 and 2 move, asked once.
- Drag several from each trade column to where one stack may go.

### Phase 4: documents

- IMPLEMENTATION-NOTES (a new entry, "UI consistency" and "Stack controls") and CLAUDE.md.
- TODO.md: this item is removed, and so is "Shift+click to move a whole stack". Its idea of buying as many as the player can afford
  stays as a smaller item.

## Tests

- **No unit is made or lost**, for every move of several stacks, by every amount, into an empty, partly full and full inventory.
- **Several equal one at a time** for giving, taking and staging, by every amount: the same units end up in the same places.
- **Amounts:** each stack gives what it would alone, a stack of 5 and one of 2 giving 3 and 2 for a chosen 3; the prompt opens once.
- **Deals:** four stacks make one `ShopDealCompletedEvent`; equal items are priced together; a deal refused for one stack moves none.
- **Drops:** one pile, one hit and one lock from the air; one stack in use refuses all; a stack gone on arrival doesn't.
- **Menu and drag agree** for every pair of windows, with one stack and with several.
- **Gestures**, driven through a real `UiInputController`: ranges across rows, in each sort order, over cells that can't join, and with
  the anchor hidden.
- The selection when its stacks are moved, combined, used up or picked up again, and when its window closes.

## Risks

- **Phase 2 replaces a field that tests and the hotbar read.** Both move to `ItemSelection`.
- **Large inventories.** Phase 1 measured one refusal check of 200 stacks at about 0.4 ms (Debug build). Finding the most that can be
  afforded asks several times, so it runs when a menu opens or something changes, never every frame.
- **The toolbar's count tile is sized for "12 items".** The longer text has to fit beside Sort and Search at the window's narrowest.

## Not in this plan

- Dragging a rectangle to select: a press on a cell starts a drag. `PLAN-multi-select.md` left it out too.
- Moving between cells with the arrow keys.
- Selecting several cells in the Actions window, or Gold and Credits together with items.
- Binding several stacks to several slots at once.
- "Mark items as Sell": its own TODO item, which can sell through Phase 1's deal of several stacks.

## Answers (2026-12-25)

1. **When a container has room for only some of the stacks, those move** (Decision 5), and the rest stay selected.
2. **Amounts apply to each stack on its own** (Decisions 5 to 8). Ctrl and Shift are not ignored for several stacks, and the menu offers
   the same amounts. Choosing asks once: 3 from a stack of 5 and a stack of 2 takes 3 and 2.
3. **Actions include hidden selected cells** (Decision 4), with the count shown.
4. **The TODO item "Shift+click to move a whole stack" goes** (Phase 4), since Shift+click selects a range.
