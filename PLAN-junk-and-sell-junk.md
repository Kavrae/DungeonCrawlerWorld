# Junk: mark stacks, sell them all in one press

For the TODO item "Mark items as Sell ("junk"), and a bulk-sell-tab button in shop mode". Status: **proposed, nothing built**.

The player marks stacks as junk at any time. While a shop is open, a "Sell junk" button in their Inventory window sells every
marked stack the shown tab lists, in one deal.

Two things in the TODO entry are out of date: there is no `IsDisabled` field on `InventoryItemStackComponent` any more, and
`ShopActions.TrySellToShop` is now `ShopCommands.TrySellToShop`, over `ShopDeals`.

## Decisions to confirm

The first three change what the player sees most.

1. **New loot joins a junk stack, but only when there is no equal unmarked one.** Mark your rat pelts once, and the pelts you pick up
   later are junk too. If you hold both a kept and a junk stack of an item, arrivals join the kept one.
   - This covers everything that arrives: loot, grants, and purchases.
   - The alternative is that arrivals always start an unmarked stack. Nothing new is ever sold by surprise, but every
     pickup has to be marked again.
2. **The button sells what the tab lists, search included.** With "pelt" typed in the search box, only listed junk is sold. This differs
   from a selection, which acts on hidden stacks too, because a selection is made stack by stack and shows its hidden count.
3. **It is called junk, not "Sell".** The menu already has a "Sell" that sells now. The rows are "Mark as junk" and "Unmark as junk", and
   the button reads "Sell junk: 4 stacks, 120G".
4. **What you already hold never changes its mark by itself.** Firing a wand, lighting a toggle or a cooldown ending moves units between
   your own stacks. Those units join only a stack with the same mark, or start their own.
   Without this, a kept wand fired down to a junk wand's charges would become junk.
5. **A stack you combine by hand takes the mark of the stack it goes into**, as it already takes that stack's hotkeys. A split-off part
   keeps the mark.
6. **The mark is the player's, and ends when the stack leaves them**: sold, given or dropped. A stack staged in the trade window
   is still theirs, so it keeps its mark there and back. It is not swept while staged.
7. **Anything the player can trade away can be marked**, whether or not a shop is open. Loot boxes can't. A stack on the hotbar can be marked and
   sold, as a direct sale allows today.
8. **The sweep passes over what the shop won't take** (wrong kind of item, or already at its stock cap); those stacks stay marked. If the shop's
   Gold runs out, it sells in the order shown, the last stack in part, and the rest stays marked.
9. **No confirmation prompt.** The button already says how many stacks and how much Gold.

## How it works

### The mark (Game, `Modules/Inventory`)

- `InventoryItemStackComponent.IsJunk`, a described `bool`. Its fields use 28 of 32 bytes today, so it should fit in the padding. Snapshots and the
  admin inspector get it through the property table.
- `InventoryActions.SetJunk(entityId, stackInstanceIds, isJunk)`, bound on `InventoryCommands`. It refuses anyone but the player and items
  that can't be traded, and doesn't write a stack that already has that mark, so the grid doesn't rebuild for nothing.
- `StackTemplate` carries the mark, but `Matches` keeps ignoring it, so Combine still sees a junk and a kept stack as equal.
  The two ways of joining become explicit:

| Units come from | Join | Used by |
|---|---|---|
| Outside | an unmarked equal stack first, then a junk one; a new stack is unmarked | `AddItem`, `AddItemWithOverride`, `MoveUnits` |
| The player's own stacks | only a stack with the same mark; a new stack keeps it | `MoveOneUnit`, `MoveOneUnitIntoCooldown`, `EndCooldown`, `MoveTradeOfferUnits` |

- `MoveUnits` moves a whole stack by copying its struct, so that copy must clear the mark, except for a trade column. This is the
  easiest place to leak a mark into a shop or corpse, so it gets its own tests.

### The sale (Game, `Modules/Shops`)

- `ShopDeals.SaleOfWhatIsTaken(...)`: from an ordered list of stacks, the one `ShopDeal` the shop takes now, with its stack count
  and Gold. Completed by the existing `ShopCommands.TryCompleteDeal`, so it is priced together, all at once, and announced once.
  - It drops the stacks refused for themselves (`NotAccepted`, `ShopStockFull`), then tries the rest whole, which is the usual case.
  - On `GoldMissing` it adds stacks in order while the deal rule allows, and takes the most of the first that doesn't fit whole
    with `FindLimit`. If not even one unit fits, it goes on to the next stack.
  - Every answer comes from the deal rule. It never divides Gold by a price.
- Two stacks of one item sell together even if the first alone would reach the cap, as selling a selection does today.

### The window (Presentation)

- **Menu:** `BuildItemContextMenu` gains one row on the player's own tradeable cells. With several selected it reads "Mark 4 stacks as junk",
  hidden ones counted as other rows do. It unmarks only when all of them are junk; otherwise it marks them all.
- **Cell:** a small Gold coin in the icon's top-right corner, the one corner a cell leaves free. It uses the existing Gold sprite, with its "G" glyph as fallback,
  so no new art is needed. Drawn in `InventoryItemStackCell.DrawIcon`, so icons, cards and trade cells all show it. The icon isn't greyed, since grey already means "can't be used or sold".
- **Button:** in the Inventory window's currency row, where the loot window has "Take All" (`CurrencyRowButton`). The toolbar is
  the other candidate, but it would need a UIEngine change and gets crowded when a comparison shrinks the window.
  - It shows only while a shop is open. It is disabled, reading "Sell junk", when nothing listed can be sold.
  - `CurrencyRowButton` needs a label that can change and a "shown" condition. The amounts must not go to two rows here: that rule is
    for narrow windows, and this one is 968 pixels wide.
  - `TabbedContent` gets a public `ActiveContent`, so the window can ask the shown tab's grid for its listed junk.
- **One path:** the label, Enabled and the press all use the same `SaleOfWhatIsTaken` answer. It is kept until `ShopDealInputs` or the listed stacks change,
  and worked out again at the press.

## Phases

Each ends with a build, the full test run and an in-game check by you before the next starts.

### Phase 1: the mark
`IsJunk`, `SetJunk`, the two ways of joining, the menu row and the coin.

Tests: each row of the table above; mark cleared on sale, gift and drop; kept through staging and cancelling; split and combine;
loot box and non-player refused; mixed selection marks all; snapshot round trip.

Check in game:
- [ ] Mark a stack, unmark it, and mark several at once with a mixed selection.
- [ ] The coin reads clearly in Icon and Card view, beside a hotkey label, a count and a rarity frame.
- [ ] Pick up more of a junk item: it joins. Split off part, unmark it, and pick up more: it joins the unmarked part.
- [ ] Fire a kept wand down to the same charges as a junk one: they stay apart.
- [ ] Drop a junk stack and pick it up again: the mark is gone.

### Phase 2: the sale and the button
`SaleOfWhatIsTaken`, `ActiveContent`, the row button.

Tests: everything taken; wrong kind and capped stacks passed over; Gold running out mid-stack; an unaffordable first stack doesn't
block a cheaper one; one event per press; the price on the button equals the Gold paid; search and tab limit the sweep; staged stacks are left alone.

Check in game:
- [ ] The button appears with the shop and goes with it, and the currency amounts don't jump.
- [ ] The count and Gold follow the tab, the search box and each mark, and match what is paid.
- [ ] At the potion shop, other junk stays marked and unsold.
- [ ] With more junk than the shop has Gold for, it sells part and the rest stays marked.

### Phase 3: measure and close out
- Time the button's answer in Release with 200 junk stacks the shop can't fully afford, the worst case: each step values the whole deal so far.
  If it takes over 2 ms, keep a running total per item instead of revaluing.
- Notes: a new `ImplementationNotes/junk.md`, indexed. One line each in `Presentation/CLAUDE.md` (the button's one path) and the inventory notes,
  whose "nothing else marks a stack as different" needs the junk exception.
- Remove the TODO entry and delete this plan.

## Not included

- Marking by item type or rule ("all Common items"), a Junk tab, and sorting by junk.
- A mark on a hotkey or modified click.
- "Add all junk to trade", and dropping all junk.
