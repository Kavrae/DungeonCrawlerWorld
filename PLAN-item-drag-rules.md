# One rule set for what can be dragged and where it can drop

(TODO.md "Investigate one rule set for what can be dragged and where it can drop". Investigated 2026-12-26 against commit
`4d04637f`. **Awaiting review: the decisions below are proposals.** Findings come from reading the code, not from running it.)

## Verdict

**Consolidate, but not onto the payload.** Three different questions are mixed together today. Each should have one home:

| Question | Example | One home |
|---|---|---|
| What may this item ever do? | A loot box never leaves its owner | Game: `ItemRestrictions` |
| Would this drop do anything? | The shop can't afford it, the slot is locked | The move or command the release calls (mostly true already) |
| Is it worth picking up at all? | A loot box has nowhere to go | One new pickup rule, built from the first two |

The handlers and resolvers stay split by feature. They decide what a drop *means*, which isn't duplicated.

**Why not capabilities on the payload, worked out at pickup:** they would be a second copy of answers the release asks for
again, and could go stale. A drag over the map closes the inventory and the game goes on, so a stack can come into use mid-drag.
Most answers also depend on the target (which slot, which shop, how much room), so every gate would still have to ask. It would
also undo the settled rule that the refusal cursor asks the very move the release makes (IMPLEMENTATION-NOTES "Selecting several
stacks in the item grids").

## What exists today

The TODO entry lists five places. "Can this leave its owner" and "can this be bound" are in fact asked in more:

- **Leaves its owner** (`ItemDefinition.CanTrade`) is read directly by `InventoryActions` (moving and looting),
  `ItemDropRefusals`, `ShopActions.CanTrade` and `InventoryGridContent.ReasonNotToJoinOthers`, and
  through the cell by the drag start and three menu checks. `RandomSingleStackContents` reads the copy on `DefinitionSummary`.
- **`ItemRestrictions` already says it is "the one place a new restriction is added"**, but only the Item Details text reads it.
  A restriction added there today would be described and not enforced.
- **Can be bound** (`ItemHotkeyBindingQueries.CanBind`) is asked by the cell at the start of a drag and by `TryBindItem` at the
  end. Nothing asks it in between.
- **Moves are sound.** Giving, taking, selling, buying and dropping all ask Game for the refusal and the release alike,
  including "nothing is dropped while a shop is open" (`ItemDropPlacement`).

### Problems found

1. **Fixed 2026-12-28** (a locked slot refuses every drop and doesn't glow; the rest of this plan is untouched).
   **Dragging a hotbar binding onto a locked slot lost it.** `HotbarContent.CanSlotHold` didn't check for a locked slot, so the
   slot glows and isn't refused. `ResolveDroppedBinding` then clears the old slot, and `BindItem`/`BindAction` refuse the new one.
   It needs a visible locked slot, which means 6-9 or 11-19 unlocked expansion slots. The player starts with 5, so it can't
   happen yet.
2. **An item that can be traded but not bound would be invited by every slot, then refused silently.** No such item exists: loot
   boxes, the only unbindable items, can't be traded either and never start a drag. The first one added would show this.
3. **With a shop open, an item it doesn't trade in can't be dragged at all**, not even to the hotbar or to split it, although
   Split is in its menu. `AllowsDragStart` asks only "can this be staged".
4. **That start check is all that stops such an item being staged.** `StackMoves.AddToTrade` checks room, not whether the shop
   trades in the item. Fixing 3 alone would let any item into the trade column, so the two must be fixed together.
5. **Small duplicates:** "is this from the player" is written in both `HotbarBindingDropHandler` and `DragDropArming`; "is this a
   trade column" in both `MapDropHandler` and `TradeDragDropResolver`.

## Decisions to confirm

1. **Consolidate as in the verdict**, rather than leave it alone or put capabilities on the payload.
   *If you prefer "no change":* do only problem 1, and delete the TODO entry.
2. **With a shop open, the player's own item can be dragged if it can be bound**, even if the shop doesn't trade in it. The shop
   and trade columns then show the refusal cursor. This is the one visible change in ordinary play. The cell stays grey.
3. **Splitting is not a reason to pick something up.** Otherwise loot box stacks would become draggable only to split them, which
   their menu doesn't offer. An item picked up for another reason still splits, as now.
4. **Restrictions stay on the item definition for now.** A quest item or a bound-to-owner item fits there. An equipped item is a
   state of one stack, and TODO "Equipment (Engine)" hasn't settled how a slot stores it, so nothing is built for it. When it
   lands, the check goes behind the same `ItemRestrictions` methods, whose callers will then need to pass the stack.
5. **Item Details doesn't start listing "can't be bound"** on loot boxes. Only the enforcement moves.

## Phase 1 -- one answer for each fact, and the hotbar asks it

Nothing changes in ordinary play.

- **`ItemRestrictions`** gains `CanLeaveOwner(ItemDefinition)` and `CanBindToHotbar(ItemDefinition)`. `Of` is built on the first.
  - Every Game and Presentation read of `CanTrade` as a rule goes through it. The codec, stack equality
    (`AreEquivalentOverrides`) and `DefinitionSummary` keep reading the field, as they handle data.
  - `ItemHotkeyBindingQueries.CanBind` is removed. Its doc comment currently sits merged with `Unbind`'s; that gets tidied.
- **`HotkeyBindingCommands.CanBindItem(entityId, slot, stackInstanceId)`** and **`CanBindMenuCommand(slot)`** join
  `CanBindAction`, and each `TryBind...` calls its own.
- **`HotbarContent.CanSlotHold(slot, drag)`** becomes the whole answer: not locked, and the matching `CanBind...`. The refusal
  cursor, the glow and `ResolveDroppedBinding` all use it, and nothing is unbound until it says yes (problems 1 and 2).
  - The glow's answer is worked out per slot when the ghost appears, replacing `_isDefaultAttackAcceptingDrag`, not per frame.
- **`DragPayload.IsBindableBy(playerEntityId)`** replaces `CanBindToHotbar` and both "is this from the player" checks. It covers
  only the kind of payload: not currency, not several stacks, not another inventory's.
- **`ReservedEntityIds.IsTradeOffer(entityId)`** replaces the two copies.

**Tests** (each with its own item definitions, never shipped content):
- A binding dragged onto a locked slot stays where it was, for an item, an action and a menu command.
- A locked slot refuses and doesn't glow.
- An item that can be traded but not bound is refused by every slot, and the slot's old binding survives.
- `CanBind...` and `TryBind...` agree for every slot.

**To check in game:** drag items, actions and menu commands onto, between and off slots; drag an item onto the default attack
slot (refused); drag Gold and several stacks over the hotbar (refused).

## Phase 2 -- one pickup rule

- **New `ItemPickupRule`** (`Presentation/Input/DragDrop`), registered first among the drop handlers. It is the only game class
  that implements `AllowsDragStart`, and it claims no drops. By what is dragged:

  | Dragged | Can be picked up when |
  |---|---|
  | One stack | It can move away, or it is the player's own and can be bound |
  | Several stacks | Every one can move away |
  | Currency | As now: not a standing shop's, unless that shop is the one open |
  | From a hotbar slot or the Actions window | Always |

  **"Can move away"**: `CanLeaveOwner` and, while a shop is open, the shop trades in it. A stack already in a trade column can
  always be taken back, as its "Remove from trade" option can.
- **`InventoryGridContent.ReasonNotToJoinOthers` asks the same "can move away"**, and only turns the reason into its text. So what
  can be selected with others and what can be dragged with others can't drift apart.
- **`StackMoves.AddToTrade` takes the shop** and allows nothing the shop doesn't trade in (problem 4). The menu and the drag both
  go through it, so both are covered.
- **Removed:** `DragPayload.CanStageInTrade`, `InventoryItemStackCell.CanBindToHotbar` (with its `Configure` parameter), the
  cell's own rule check in `TryBeginContentDrag`, and `InventoryTransferDropHandler.AllowsDragStart`.
  - `IsDragSource` stays: whether a cell is only a picture is the cell's to know.
  - The cell's `CanStageInTrade` stays, for its greying and menu.

**Tests:**
- With a shop open, an item it doesn't trade in: starts a drag, binds to a slot, splits with Ctrl, and is refused by the shop's
  grid, both trade columns and the map.
- The same item in the *shop's* grid still can't be picked up.
- `AddToTrade` of an item the shop doesn't trade in moves nothing, tested directly and not only through a drag.
- A loot box never starts a drag, shop open or not, one or a stack.
- An item that can't leave its owner but can be bound drags to the hotbar and is refused everywhere else.
- `Drag_IneligibleShopCell_NeverStartsADragAtAll` is rewritten: the drag now starts, and the shop refuses the drop.
- `LootboxCell_CanNeitherBeTradedNorBoundToTheHotbar` moves to the restriction and the pickup rule.

**To check in game:**
- Open a shop that trades only some items. Drag a grey item to a hotbar slot: it binds.
- Drag it over the shop, both trade columns and the map: refusal cursor, and nothing moves.
- Ctrl+drag a grey stack to an empty cell: it splits.
- Drag an item the shop does trade in: sells and stages as before. Drag it back out of the trade column.
- Drag a loot box: nothing is picked up.
- Loot a corpse, give to a chest and drop on the ground, one stack and several.

## Phase 3 -- write it down

- IMPLEMENTATION-NOTES: extend "Drag-drop resolution extracted into per-feature resolvers" with the three questions, why the
  payload carries no capabilities, and this guide:

  | A new restriction on | Goes in |
  |---|---|
  | An item, always (a quest item) | `ItemRestrictions`; every move, drop, sale, bind and pickup follows |
  | A slot | `HotkeyBindingCommands.CanBind...` |
  | A destination | That destination's `StackMove` or drop rule, never a handler |
  | A new kind of payload | `ItemPickupRule`, and the handler for wherever it lands |

- Correct what names the old rules: `ImplementationNotes/loot-boxes.md` ("Untradeable items and the hotbar"),
  `ImplementationNotes/uiengine-split.md` (`AllowsDragStart`), and one line each in `Presentation/CLAUDE.md` and `Game/CLAUDE.md`.
- Delete the TODO entry and this plan.

## Cost and risk

- **Per frame:** while a drag is over a slot, `CanSlotHold` adds a stack lookup and an item lookup. The pickup rule runs once
  per press. No benchmark is needed.
- **Main risk:** Phase 2 replaces the check that kept untradeable goods out of the trade column. `AddToTrade` therefore goes in
  first, with its own test, before the start check is loosened.
- **Overlap:** `PLAN-remove-xna.md` (mostly `using`s) touches the same Presentation files. Do one plan at a time.

## Not in this plan

- Equipment, quest items and bound-to-owner items themselves.
- Splitting `CanTrade` into separate sell, drop and trade restrictions: nothing needs it yet.
- UIEngine's `IContentDropHandler` and the Workshop's folder dragging, which are unaffected.
