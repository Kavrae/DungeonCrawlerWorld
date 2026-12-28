# Junk: mark stacks, sell them in one press (2026-12-27)

The player marks stacks as junk from the item menu. While a shop is open, "Sell junk" in the Inventory window's currency row sells it
every marked stack it takes, whichever tab is open or search typed, in one deal.

- **The stack holds the mark** (`InventoryItemStackComponent.IsJunk`), shown as the tag `Item.Junk`, not its item's definition.
  Definitions are shared by every stack of an item; a private copy per marked stack would follow it into shops and corpses and stop loot from
  joining it. Shops match the item's own tags, so marking never changes who buys a stack.
  - The Junk tab and the tab list both ask `InventoryTagQueries`. A junk potion is still under Potion and Consumable.
  - `InventoryActions.SetJunk` marks only the player's own stacks, of items that can be traded, so never a loot box.
- **Where units come from decides their mark** (`StackTemplate`):
  - From outside -- loot, grants, purchases -- they are junk when the player holds the item as junk and none of it unmarked, otherwise
    unmarked (`ArrivingAt`). A kept stack that is cooling down, or a kept toggle that is lit, still counts as held, and units past a full stack keep the mark of the stack
    they filled.
  - Between the player's own stacks -- a wand fired, a toggle lit, a cooldown ending, a trade staged or taken back -- they keep the one they
    had, and join only a stack with the same one. Otherwise a kept wand fired down to a junk wand's charges would become junk.
  - Combining by hand ignores the mark (`IsInterchangeableWith`), and the result takes the target's. A split keeps it.
  - It ends when the stack is sold, given or dropped. A whole-stack move copies the component, so `MoveUnits` sets it explicitly.
- **The sale** (`ShopDeals.SaleOfJunk`) is one `ShopDeal`, all or nothing and announced once:
  - Junk the shop doesn't trade in, or holds its limit of, is left out and stays marked. So does junk staged in the trade window.
  - When the shop's Gold or room runs out, the longest-held sells first, the last in part. A stack it can't afford one unit of is passed over.
- **The button** (`SellJunkButton`) keeps its answer until `ShopDealInputs` changes, and asks again at the press. It keeps its width while
  hidden, so the currency amounts don't move.
- **Cost** (Release, 200 junk stacks): 0.9 ms when the shop can afford it all, 0.4 ms when it can afford half. The second took 16 ms
  while each stack added revalued the whole deal, so `MostTaken` keeps a running total per item instead.
  `AtEveryAmountOfGold_ItIsWhatTheDealRuleTakes_AndNoMore` holds it to the deal rule.
