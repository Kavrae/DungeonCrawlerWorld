# Plan: Shop cells greyed by the shop deal rule

**Status:** drafted 2026-12-25; revised the same day to show how much of a stack can be dealt (Decision 1), and Decision 2 accepted. Complete 2026-12-25: both phases built, Phase 1 and Decision 5 (added from its check) checked in game. From TODO.md "Shop cells greyed by the shop deal rule".

## Goal

While a shop is open, a cell shows what the shop deal rule would do with its stack: take all of it, part of it, or none. That is the same
answer its menu and its drag give. Working it out costs almost nothing while nothing changes.

## Today

- **The grid has its own rule.** `InventoryGridContent.UpdateShopEligibilityState` checks the item's tags and the payer's Gold.
  It doesn't check the sell cap or room, so an item the shop holds its maximum of looks sellable.
- **It does that work every frame.** For every cell it finds the stack, walks the shop's whole stock and prices the stack.
- **Prices can go stale (found by reading the code, not seen in game).** A cell's price and its red or green colour are set only
  when its own inventory changes. Staging the shop's potions in a trade lowers the shop's stock, but the player's potion
  cells keep the old price, and a sale then pays a different one.

Three things in the TODO item are out of date:

- `ShopTradeEligible` now only greys the icon. The menu, the drag and the double-click already ask the deal rule through `StackMoves`.
- The sell cap stops the player selling, not buying, so the wrong cells are in the player's grid, not the shop's.
- The "no room" refusal can't happen today: the player and both shops hold unlimited stacks. It is covered anyway,
  because the deal rule is what gets asked.

## Decisions

### 1. A cell shows how much of its stack can be dealt

In Card view, for a stack of 50 at 5 Gold each:

| What the deal rule takes | Count | Price | Icon and name | Verb in the menu |
|---|---|---|---|---|
| All 50 | 50 | 250G | normal | enabled |
| 10 of them | **10**/50 | **50**/250G | normal | enabled, "All" disabled |
| None | 50 | 250G | all grey | disabled |

- In the middle row the first number is drawn as usual and "/50" and "/250G" are grey, so what stands out is what you can have.
  The two halves match: 10 cost 50, 50 cost 250.
- The slash shows only when it says something. A stack you can take whole looks as it does today, and one you can't take any
  of is grey rather than "0/50".
- It works the same for selling, when the shop's Gold runs out first.
- **Both prices come from the deal rule**, never from a price per unit: each unit's price depends on the shop's stock, so 10 of
  50 rarely cost exactly a fifth.
- **The numbers only inform.** A plain drag or a double-click still means the whole stack, and is refused when it can't all be
  dealt. "Buy" > "Choose" already stops at the same number, 10.
- **Icon view:** a cell is 36 pixels wide, too narrow to read "123/999". So only the count goes grey, and the numbers are in
  Card view and the menu (see Questions).

**Other games.** I found none that shows "10/50" in the shop's list. They show a price there and leave the amount to a quantity prompt:

| Game | In the list | Buying part |
|---|---|---|
| World of Warcraft, vendors | the price goes grey when you can't afford it | the quantity prompt stops at what you can afford |
| World of Warcraft, auction house | materials have no stacks, only a price each | you choose a quantity and see the total |
| Final Fantasy XIV, market board | a listing is a whole stack | not possible, by players' accounts; a long-standing complaint |
| Guild Wars 2, trading post | a price each | you choose a quantity |

- Pricing one unit avoids the problem. Our cells price a whole stack, so ours raise a question that theirs don't, and showing the
  numbers answers it better than a grey price alone.
- The vendor row is from a public copy of the game's interface code. The rest are from official posts, wikis and forums.

### 2. What grey means in a trade column

- Today a column's cell goes grey when the stack couldn't be bought or sold outright for Gold. In a barter that is
  misleading: the trade may be fine, because goods are paying for it.
- Instead it is grey when **the item itself stops the trade**: the shop is at its cap for it, or doesn't trade in it. That is
  often why Complete is disabled, and nothing on screen says so today.
- It asks the same deal rule Complete reads, with that one stack offered for nothing in return. Gold never greys it. The shop's
  column is never grey while the shop is open, since the shop can always give what it has.
- A column shows no slash: whatever is staged is offered whole.
- Dragging out of a column to buy or sell outright is unchanged: the refusal cursor already answers that.
- Staging is unchanged: `CanStageInTrade` stays tags only.

### 3. When it is worked out

- **Once per grid when something changes, not per cell.** The grid keeps the inputs of its last answer and compares them each frame:
  - the open shop, whether it still trades, and its prices for this player (Charisma included);
  - the inventory versions of this grid, the player, the shop and both trade columns;
  - the player's and the shop's Gold.
- Same inputs: nothing is done. Different: every cell's amount, prices and stock colour are worked out together, which also fixes
  the stale prices.
- Each cell is asked about the whole stack first. Only if that is refused is the most it can deal searched for
  (`GetPurchaseLimit`/`GetSaleLimit`, the search the menu uses).
- Rebuilding the cells forgets the kept inputs. New cells come from a pool and may hold an old state, a bug this grid has had before.
- **Why not the TODO's two ideas.** A cache per cell needs the shop's stock of each item to know whether it is valid, and finding
  that is the walk we want to avoid. A span of stack ids removes one allocation but still evaluates a deal per cell per frame.

### 4. One list of inputs, shared with the drag

- The refusal cursor already does this (`InventoryTransferDropHandler.RefusalInputs`), with nearly the same list. The shop part
  becomes one type, `ShopDealInputs` (Presentation), that both use. A new input is then added in one place.
- It gains two things the drag's list lacks: the shop's prices for this player, and the trade columns' versions.

### 5. Gold in the trade window still counts

- Added 2026-12-25 from the Phase 1 check. Gold you have staged in a trade is still yours, so a direct buy counts it. The same goes
  for the shop's staged Gold when you sell.
- Payment comes from the inventory first, and the trade window pays only what is still owed. The cell, the menu, the drag and the
  payment all read this from the deal rule (`ShopCommands.WithTradeOffers`, bound once by the shell).

### 6. No other new rule in Game

- `ShopCommands`' refusals, limits, prices and `EvaluateDeal` already answer everything here.
- Found while building: two speed fixes inside Game, with the same answers. A purchase's or sale's refusal values the stacks once
  instead of twice, and `ShopStockPricing.GetTotalStock` compares item handles instead of looking up a Guid for every stack.
- The grid's own Gold check is deleted.
- `ShopTradeEligible` becomes the number of units that can be dealt, with their price, and the cell is grey at none. It stays
  separate from `CompareState`. Outside a shop nothing is grey because of it.

## Phases

Each ends with the tests passing and a stop for your check.

### Phase 1: the deal rule decides, when something changes

- `ShopDealInputs`, used by the grid and the drop handler.
- `UpdateShopEligibilityState` replaced by the pass in Decision 3, and the amount and price on the cell.
- Card view's "10/50" and "50/250G", and Icon view's grey count.
- Trade columns by Decision 2.

Check in game:
- With the shop open, spend Gold until you can afford part of a stack but not all of it. Card view shows something like "3/5" and
  "18/30G", and "Buy" > "Choose" stops at the same number with the same price. Buy that many: it costs what the cell said.
- Switch to Icon view: that stack's count is grey and its icon normal.
- Spend until you can't afford one: the whole cell goes grey, with no slash, and "Buy" is disabled.
- In the Workshop, set Health Potion's maximum shop stock to 1, publish, and open a shop that has some. Your Health Potions are
  grey and "Sell" is disabled. "Add to trade" still works. In the trade column the potion is grey and Complete is
  disabled. Put the value back afterwards.
- Stage an item you can't afford from the shop: it isn't grey in the column.
- Stage a stack of the shop's Health Potions: the price on your own Health Potions changes at once, and selling them pays that price.
- In the potion shop, your scrolls are grey and can't be staged, as now.
- Arm Compare with a shop open: the green glow and the grey still show together.
- Close the shop: nothing is grey because of it.

### Phase 2: documents

- IMPLEMENTATION-NOTES: the shop bullets under "UI consistency", the `RefusalInputs` bullet under "Selecting several stacks", and the
  older note naming `ShopTradeEligible`.
- CLAUDE.md only if a line there becomes wrong. The comments that still say grey blocks a drag. Delete the TODO item.

## Tests

- **The cell agrees with the menu:** over a range of Gold, stock, cap and quantity, a cell is grey exactly when its verb is
  disabled, has no slash exactly when "All" is enabled, and otherwise shows the most "Choose" allows. Both grids.
- The partial price is what buying or selling that many then moves, across a change of price band.
- The longest count and price ("999/1000", "99999/999999G") fit a card without overlapping.
- At the cap: refused in the player's grid, still stageable, refused in the player's column.
- A column isn't grey for lack of Gold, on either side.
- Each input alone brings the cell up to date: Gold on each side, the shop's stock, a stack staged and taken back, Charisma, the
  shop destroyed.
- The price shown is the price paid after the shop's stock changes through a trade column.
- Nothing is evaluated or allocated by an update in which nothing changed.
- Cells reused from the pool, and a grid opened with the shop already open, are right before the first update.
- Existing `ShopTradeEligible` tests move to the new number. None should need a different answer, since each is about one
  unit, a wrong tag, or too little Gold for even one.

## Risks

- **A missed input leaves a cell wrong until something else changes.** The per-input tests are the guard, and the single shared
  list means there is one place to get right.
- **Cost of one pass.** A stack that can't be dealt whole searches for its limit, about 10 tries for a stack of 999, and each try
  searches the holder's stacks, so a very large inventory costs the square of its size on the frame something changes. A performance
  test with 200 stacks on each side, all only partly affordable, checks it stays a small part of a 16.67 ms frame. Built:
  about 1 ms in Release and 3.5 ms in Debug, after the fixes in Decision 6 (8 ms and 17 ms before).

## Not in this plan

- Saying why a cell is grey ("The shop wants no more") in Item Details or at the cursor. It would be a small addition once the
  cell knows its refusal.
- Making a plain drag buy as many as you can afford.
- Stopping the remaining per-frame work for Compare in the same method.

## Questions

Answered 2026-12-25; don't re-ask:

1. Trade column cells go grey only when the item blocks the trade (Decision 2): yes.
2. In Icon view a grey count is enough (Decision 1): yes.
