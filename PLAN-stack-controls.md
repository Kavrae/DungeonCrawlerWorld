# Plan: Stack controls and partial stacks

**Status:** complete 2026-12-24, every phase checked. Confirmed 2026-12-24, all four recommendations accepted. Phase 1 built and checked 2026-12-24. Phase 2 built 2026-12-24 and revised after its first check (submenu under the verb, smaller prompt, menu mode left stuck by submenus fixed), checked 2026-12-24. Phase 3 built and checked 2026-12-24. Phase 4 built and checked 2026-12-24. Phase 5 built and checked 2026-12-24. From TODO.md "Stack Controls and Partial Stacks".

## Goal

The player can move all of a stack, half of it, or an exact amount, with the same drag keys and menu options in every item
grid and on the map. They can also split a stack in their own inventory, and combine two equal ones.

## Today

- **Four ways to move units, with different rules:**

| Method (`InventoryActions`) | Moves | Joins equal stacks at the destination | Used by |
|---|---|---|---|
| `TryTransferStack` | the whole stack | never | Give, trade staging, shop deals |
| `TryLootStack` | the whole stack, or what fits | yes | Take, Drop All, NPC looting |
| `TryGiveOneUnit` | one unit | yes | Drop, a toggle set down |
| `MergeIntoEquivalentStack` | within one inventory | yes | after a purchase, after a cooldown |

- **A shop deal names whole stacks** (`ShopDealSide.StackInstanceIds`). Its bulk prices already take any quantity.
- **Selling out of a trade column takes three steps:** back to the player, sell, and undo if the sale fails.
- **A drag carries no amount** (`DragPayload`), and picking something up isn't told which keys are held.
- **A drop on the grid it came from does nothing.** The grid doesn't say which cell was under the cursor.
- **"Drop" means one unit on an item, but all of it on a currency.** "Drop All" means the whole stack on an item, and both
  currencies on the currency row.

**Neither of the TODO's two blockers still holds:**
- *The quantity prompt:* `ModalDialog`, `NumericField` and submenus all exist now.
- *Drag-to-reorder:* grids are always sorted, so combining only needs to know which cell was dropped on. Reordering stays
  its own TODO item.

## Decisions

### 1. The controls

| Amount | Drag | Menu |
|---|---|---|
| All of it | Drag | The verb: "Give" |
| Half, rounded down, at least 1 | **Ctrl+drag** | "Give" > "Half (10)" |
| An exact amount | **Shift+drag**, then a prompt on release | "Give" > "Choose" |
| One | Shift+drag, then Enter | "Give" > "One" |

- **Why these keys:** Shift for an exact amount is the habit from WoW and Path of Exile (from memory, not looked up for this
  plan). Minecraft's right-click for half isn't available, because a right click opens the menu here.
- **The keys are read at the press**, so letting go of one mid-drag changes nothing.
- **They fit the planned cell multi-select.** Its Ctrl+click and Shift+click are clicks, and these are drags.
- **A double-click still moves the whole stack.** No new click gestures.
- **A stack of one** ignores the keys: it moves, with no prompt and no submenu.
- **Alt isn't used.** Over the map it means Force Move and item labels.

### 2. A verb alone means everything in the cell

- Every cell's menu reads the same way: "Drop", "Give", "Take", "Sell", "Buy", "Add to trade" and "Remove from trade" each open
  a submenu: "All", "Half (10)", "One", "Choose" (changed after Phase 2's first check; it was a verb and a "Part" row).
- A plain drag or a double-click still moves the whole stack, as "All" does.
- **"Drop" on an item changes from one unit to the whole stack**, and "Drop All", "Sell All" and "Buy All" go away on items.
  "Drop" then means the same on an item as on a currency.
- An item cell's "Take All" ("Loot All" on a corpse) is gone (second check): "Take" > "All" takes the stack. Everything the container
  holds is the loot window's button and the map menu's "Take All". The currency row keeps its own until Phase 5.
- A hotbar slot's Drop follows the same rule and gets the same submenu.
- Shop rows show the price: "Half (10) - 45G". A row the deal rule refuses is disabled.
- **Alternative:** keep "Drop" as one and "Drop All" as the stack. It protects the habit, but leaves a verb whose amount
  depends on what was clicked.

### 3. The prompt

- A small popup in the trade window's colours, titled with the item's name. One row: a number box with spinner buttons, "of 20",
  and a button named for the action ("Sell", "Trade", "Drop"). No Cancel button.
- It starts at 1 with the number selected, so typing replaces it. The wheel and Up/Down step it, End sets the most, Enter
  accepts. Escape or a press outside it closes it, and nothing moves.
- **The most is what could really move:** held, that fits, and that the payer can afford. The dialog says when that is less
  than the stack: "At most 6: no more room".
- In a shop it shows the total price as the number changes.
- **For a drag it opens on release**, when the destination and so the limit are known. From the menu, "Drop > Choose"
  asks first and then arms the drop, because the tile comes after.
- The move is checked again when accepted. Cancelling moves nothing.

### 4. One primitive moves units

- `InventoryActions.MoveUnits(source, destination, stack, amount)` replaces `TryTransferStack`, `TryLootStack` and
  `TryGiveOneUnit`. The amount is a `TransferAmount`: `Whole` or `Exactly(n)`. Half is turned into a number at the press.
- It fills equal stacks at the destination first, then starts a new one if there is a free slot. What doesn't fit stays, as
  looting does now. It returns how many moved.
- **The stack that stays keeps its identity**, so a hotkey bound to it stays bound. A split-off part gets a new id. A whole
  stack that joins nothing keeps its id.
- An exact amount larger than the stack moves what is there (a potion drunk while its drop was armed).
- `InventoryView.QuantityThatFits` answers the prompt's limit, the menu's Enabled and the refusal cursor. Today the cursor
  refuses a full container even when the units would top up a stack in it.

### 5. Moves always join equal stacks

- Give, trade staging and shop sales start to merge, as looting already does. Otherwise giving potions one at a time would use
  up a corpse's 20 slots, or a trade column's.
- **Trade staging relied on never merging** so that a cancelled trade gives back the same stack. With merging, a stack can
  come back inside another one.
- To protect hotkeys, when a move between the player and their trade column dissolves a stack, slots bound to it follow it
  into the stack it joined (`ItemHotkeyBindingActions`, as when a wand's last unit moves).
- **Consequence:** two equal stacks the player split on purpose may come back from a cancelled trade as one.

### 6. Shop deals carry amounts

- A side lists stacks with an amount each. Valuing, refusing and completing stay one rule, all or nothing.
- **Selling or buying straight from a trade column becomes one deal** whose holder is the column, which `ShopDealSide` already
  allows. The three steps and the undo go.
- Selling 10 in two halves pays the same as selling 10 at once, because each unit is priced by the stock at that moment.
- The most the player can buy or sell comes from asking the deal rule, never from dividing by a unit price.
- The sell cap is unchanged: a shop below its cap still takes a sale that goes past it.

### 7. A drop is a move whose destination is a tile

- `ItemDrop`'s "one unit" and "whole stack" kinds become one stack kind with a `TransferAmount`. `ItemDrops` still decides
  where it lands.
- An armed drop, a walk that ends in a drop, a fall and a toggle set down carry the amount with no rules of their own. A toggle
  set down is `Exactly(1)`.
- **Shift+drag clashes with "Shift stands still"**: a drop out of reach never walks while Shift is held. So a drag picked up
  with Shift ignores Shift at the release, and walks as any drag does.

### 8. Splitting and combining happen in the player's own inventory

- **Split:** Ctrl+drag or Shift+drag a stack and release it elsewhere on the same grid. The part becomes a stack of its own,
  sorted beside the first. Menu: "Split" > "Half", "One", "Choose".
- **Combine:** drag a stack onto an equal one. Its units join the one dropped on, which keeps its identity, up to the stack
  limit. With Ctrl or Shift, only that part joins. Menu: "Combine" gathers every equal stack into the clicked one.
- **Equal** means what it means today: the same item, override and cooldown. A lit torch never joins an unlit one.
- Hotkeys on a stack that is used up follow it into the other.
- A stack being used (a windup or a queued use) is refused, by the check drops already make.
- Dropping back on the cell it came from does nothing. A plain drag onto an unequal cell does nothing, as now.
- **Not in containers, shops or trade columns:** moves there join equal stacks anyway, so a split would have no use.
- A split isn't protected: the next potion picked up tops up whichever equal stack comes first.

### 9. The cursor says what will happen

- The drag ghost shows the amount for a part: "10" for half, "?" for an amount still to be chosen. A plain drag looks as it
  does today.
- Over the player's own grid the cursor reads "Split" or "Combine". Because of this, a part dropped on an unequal cell can
  still split without surprising anyone.
- Over a hotbar slot it still reads "Bind". A slot holds a stack, so the amount is ignored and the ghost's number hides.

### 10. Currency follows the same scheme

- Ctrl+drag, Shift+drag and the amounts submenu work on Gold and Credits, for giving, taking, dropping and trade staging.
- An exact-amount transfer already exists (`CurrencyActions.TryTransfer`). Gold given to a shop still goes through
  `TryGiveCurrencyToShop`, which gains an amount, so its achievement still fires.
- As built: the currency row's "Drop All", "Give All" and "Take All" (both currencies at once) are gone, as "Take All" is on item
  cells. It gains "Add to trade", and a trade column's row "Remove from trade". `TransferAmount` holds an int, since Gold can pass
  65,535. Credits staged in a trade now go back to their owners when it ends; only Gold did.

## Phases

Each ends with the tests passing and a stop for your check.

### Phase 1: the rules in Game

- `TransferAmount`, `MoveUnits`, `QuantityThatFits`; the three old methods removed and their callers moved.
- `ItemDrop` with an amount; deals with amounts, and trade columns selling and buying as one deal.
- Hotkeys following a stack dissolved between the player and their trade column.

Check in game:
- Give a corpse five potions when it holds three: one stack of eight.
- Sell potions twice: the shop shows one stack. Prices match those before the change.
- Drag a stack from each trade column straight to the shop or your inventory: it is sold or bought.
- Stage a stack bound to a hotkey, then cancel: the key still works.

### Phase 2: menus and the prompt

- `NumberEntryPopup` in UIEngine: a number, limits, and a line of text built from the number. It knows nothing of items.
- One builder (`StackMove`) for the verb row and its submenu, used by the grids, trade columns and the hotbar slot.

Check in game:
- Right-click a stack of 20 in each window: the verb opens All, Half (10), One and Choose.
- Buy with too little Gold: Half is disabled, and Choose stops at what you can afford, with the price following the number.
- Drop > Choose 7, then click a tile: a pile of 7.
- A stack of one has no submenu: its verb moves it.

### Phase 3: drags

- `IContentDragSource.TryBeginContentDrag` is given the modifiers held at the press; `DragPayload` carries the amount.
- The three drop resolvers and `MapDropHandler` pass it on, and open the prompt for a Shift+drag.
- The ghost's number, and the Shift exception from Decision 7.
- As built: a resolver answers a stack drag with the same `StackMove` the menu makes (`StackMoves`), and `DragPayload.Carry` moves the
  amount or opens the prompt. A drag off a hotbar slot only unbinds it, whichever keys are held. A chest out of reach is asked about up to
  the whole stack, since its room is known only on arrival. Gold and Credits ignore the keys until Phase 5.

Check in game:
- Ctrl+drag 20 potions into a chest, a shop, a trade column and onto the ground: 10 move each time.
- Repeat with Shift: the prompt opens on release, and Escape moves nothing.
- Shift+drag onto a chest out of reach, with Shift still held: after the prompt, you walk there and it goes in.
- A plain drag and a double-click still move everything.

### Phase 4: split and combine

- `SplitStack` and `CombineStacks`, with their commands; `InventoryDropTarget` names the cell under the cursor.
- The two menu entries and the two cursor words.
- As built: each cell names its own stack as the drop target. What a release would do is one answer (`StackRearrangements`), read by
  the cursor text, the refusal and the drop. A stack in use can't give up units, but others may join it. A full target refuses the
  drop, whatever the amount. A drag off a hotbar slot only unbinds, so it never splits or combines.

Check in game:
- Split 20 potions into 10 and 10 and bind each to a key. Drag one onto the other: one stack of 20, and both keys work.
- Combine from the menu with three equal stacks: one is left.
- Drop a stack on its own cell, or a plain drag on a different item: nothing happens.

### Phase 5: currency and documents

- Decision 10.
- IMPLEMENTATION-NOTES ("UI consistency", "Item piles and dropping", and a new entry), CLAUDE.md, and the comments naming the
  removed methods. Delete the TODO item.

Check in game:
- Ctrl+drag Gold to a corpse, the ground and a trade column: half moves. Shift+drag: the prompt.
- Give a shop part of your Gold: "Angel Investor" still unlocks.

## Tests

- **No unit is ever made or lost:** every move, amount and destination (empty, partly full, full, at the stack limit), with
  the total compared before and after.
- What each part keeps: item, override, cooldown and lit state. A lit unit split off still gives light from its new holder,
  and a cooling part becomes ready on the same frame.
- Identity and hotkeys: the remainder, a whole move, a move that merges, a cancelled trade.
- Deals: two halves cost what the whole does; the affordable limit is accepted and one more is refused; a refused deal changes
  nothing.
- **Menu and drag agree:** for each window and amount, both leave the same inventories.
- Modifiers read at the press: a key released or pressed mid-drag changes nothing.
- The prompt's stack changing or vanishing while it is open.

## Risks

- **The prompt pauses the game** like any menu window, and a walk is refused while the player has paused. A drop that has to
  walk must run after the prompt closes. `NumberEntryPopup` closes before it hands over the number.
- **Phase 1 touches paths NPC looting uses.** `MoveUnits` keeps `TryLootStack`'s no-allocation reads, and a headless A/B run
  confirms it against the 60 fps limit.
- **The old methods have about 50 uses in tests.** They are rewritten to the new rule, not kept alive for the tests.

## Not in this plan

- **"Shift+click to move a whole stack"** (TODO). Double-click already does this, and Shift+click is wanted by the cell
  multi-select, so I suggest dropping its gesture. Its "as much as I can afford or fit" idea remains, and this plan supplies the
  limits it needs.
- Reordering cells by dragging, selecting several cells, and selling marked junk: their own TODO items.
- A slider in the prompt: there is no slider control yet.

## Questions (answered 2026-12-24: all as recommended)

1. **Does "Drop" on an item become the whole stack** (Decision 2)? I recommend yes. The cost is the habit: today it drops one.
2. **Shift for an exact amount and Ctrl for half** (Decision 1), or the other way round? I recommend it as written.
3. **May a split pair come back from a cancelled trade as one stack** (Decision 5)? I recommend yes. Keeping them apart would
   mean remembering where every staged unit came from.
4. **Is currency included** (Decision 10)? I recommend yes, as the last phase, so it can be cut without touching the rest.
