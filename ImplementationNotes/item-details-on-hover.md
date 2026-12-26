# Item details on hover

## Item Details on hover + Item Details Comparison

- Inventory grids have no hover summary (the hotbar keeps its own). A grid reports its hovered cell to
  `ItemHoverDetails` every update: the item's name shows at once above the cursor (`CursorLabelContent`,
  UIEngine, owner-checked like `TooltipController`), and after 1s (`DetailsDelayFrames`) Item Details
  opens 16px below and right of the cursor -- clear of a double-click on the item. No title bar, no
  Close button (Escape still closes it, `CanUserClose`), not movable. It closes once the pointer has
  been off both its item's cell and itself for 0.3s (time to cross that gap); a context menu over it
  counts as on it.
- A hover opens Item Details once: closed while its cell is still hovered (Escape, Stop Comparison), it
  stays closed until the hover ends or starts over (`ItemHoverDetails`), or the next update would reopen it.
- A click only selects (`MapViewState.ItemSelection`: "Selecting several stacks in the item grids") and fires at once:
  `UiInputController` raises a double-click-aware element's first click immediately and the second, within
  the OS double-click time (`OperatingSystemDoubleClickTime`, user32 `GetDoubleClickTime`, 0.3s elsewhere,
  no buffer), as `DoubleClicked` in its place -- so such an element's single click must be harmless as the
  first half of a double-click. The old deferred single click was dropped with this. The candidate is
  remembered with its `Element.PoolReturnCount`, not through `Closed`: a grid's cells go back to the pool
  through `CloseAllChildren`, which never raises `Closed`, and the pool can hand the same instance back
  for another stack within the window.
- Shop pricing (band table, "Shop will not buy", receipt) is Item Details' "Shop" section while a shop is
  open: the grid the item was hovered in is its `IItemShopPricingSource` (it knows its side and stock),
  polled each update and rebuilt only when its cached rows change -- cached per cell, since Item Details and both
  sides of the Comparison window poll the same grid for different cells every update; drawn by
  `TooltipRowsElement` / `TooltipRowDrawing`, shared with `Tooltip`. An item cell's "Compare" goes through
  `ItemHoverDetails.Compare` with its grid as the pricing source, so the comparison's left side keeps its
  Shop section.
- Comparison is the Comparison window: see "Comparison window". It replaced a pinned Item Details with a second
  popup below it, and before that click-to-add columns, which overlapped unreadably once title bars went.
- `DisplayMode.WrapContent` (not `Fixed`) is required for correct re-measure across rebuilds -- a
  shrinking `Fixed` window re-measures against its own stale small size (was a real bug: Tags rendered
  over Description).
- Equipped-item comparison still open (blocked on Equipment).
- Comparison now works in shop mode and across the trade window: `InventoryItemStackCell.CompareState`
  (comparison eligibility) and `DealableQuantity` (what the open shop takes: "What a shop cell shows", in "UI consistency") are
  set independently (`InventoryGridContent.UpdateCompareState`/`UpdateShopDeals`)
  instead of one overwriting the other -- the green eligible-glow is comparison-only now, a
  shop-eligible item shows no glow, just its own price-line coloring. `TradeWindow`'s two columns are
  wired into the same comparison-aware click dispatch (`onItemSelected`) every other inventory grid
  uses -- the trade window counts as inside Item Details on its own (it joins the item windows' `ElementGroup` while open),
  never through the shop window -- confirmed live as a real bug when they shared one hook: the shop and
  trade windows are open *simultaneously* (unlike corpse-vs-shop, which really are mutually
  exclusive), so a single "pick whichever one's open" `Func<Rectangle>` made the shop window's own
  rectangle invisible the moment a trade session started, reading every click on the shop's own item
  grid as "outside" and closing/clearing the anchor (or the whole comparison) instead of selecting the
  shop item.
- `UiInputController.HandleMouseRelease` also gained `ExceededContentDragTapThreshold`, mirrored off
  `ResolveContentDrag`'s own existing tap-vs-drag distance check: a genuine content-drag (release past
  `ContentDragTapThresholdPixels` from press) now skips `DispatchClick` for the origin element --
  confirmed live as a second real bug, unrelated to the one above: `_activeInteraction.Element` still
  refers to the pressed cell for the whole gesture, so dragging an item cell anywhere used to ALSO
  fire that cell's own ordinary click on release (opening/toggling Item Details, or silently adding
  the dragged item to an armed comparison) purely as a side effect of the drop, not because the player
  clicked it.

## Action/item ToString formatting

`EffectFormatting.FormatEntry`, `ActionActivatorFormatting.BuildLines`,
`TargetSchematicPlanner`/`Element` (`Presentation/UI/Targeting`) -- all take plain `Game.Modules.Actions`
types, so a future Magic Menu gets them free. Frame counts always shown as seconds.
