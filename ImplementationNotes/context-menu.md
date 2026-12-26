# Context menu

- `DropdownController` (UIEngine) opens every list: a right-click's context menu through `ContextMenuController`
  (`OpenAt`, at the cursor) and a field's choices (`OpenBelow`). Each source supplies its own `DropdownOption` list
  (shared mechanics, distributed content). One list is open at a time; opening another closes it and its submenus.
- The map's right-click menu (`MapWindow.TryOpenEntityContextMenuAt`) stacks every occupant's option group under a
  heading with its name, then the structure's and terrain's names, then Admin Mode's neighborhood and "Tile (x, y)"
  groups. The same `Element.OnRightClicked` hook drives the other menus (Window Close/Close All, notifications, an
  inventory item's options, the hotbar, currency).
- **Headings and indentation:** a heading is a plain label row, not bold. A menu
  opened with `indentsUnderHeadings` (`ContextMenuController.Open`, `DropdownController.OpenAt`, `Dropdown.Show`; off
  by default, never for a list under a field) moves every option after a heading in by `Dropdown.HeadingIndent`. The
  whole row moves -- checkbox, icon, label and hotkey -- because the indent is the row's `Element.ContentIndent`
  (`ElementHierarchyOptions.ContentIndent`): where its tiled children start, before `LeadingTileInset`, and where
  `Toggle` draws its checkbox. The row itself stays full width, so its fill and highlight do too. The map's menu
  indents; the browser filter menus don't.
- **Submenus open beside their menu.** An option built by `DropdownOption.Opening` (">" in its hotkey column) opens
  its options as a second `Dropdown` beside the row that chose it, the parent staying open with that row highlighted
  (`Dropdown.OpenSubmenuIndex`). `DropdownController.PlaceBeside`: against the parent's right edge with its first row
  level with the opening row, against the left edge when the right would leave the screen, moved up (never flipped) at
  the bottom; a submenu taller than the screen scrolls. Any depth (Admin Mode's "Grant loot box" is three levels).
  - What opens one: choosing its row -- a click, Enter, or Right. No hover-to-open.
  - What closes one: choosing its row again, choosing another submenu row in the same parent (which opens that one
    instead), a press on the parent off its options (a heading, empty space), the parent scrolling, Left, or Escape --
    each closes the menus below that parent and returns the highlight to the row. Escape on the root closes it. An
    ordinary option runs and closes every menu; a checkbox option turns and keeps them open. A press outside every
    menu closes them all (the controller is the one `ILightDismissable`; every open menu counts as inside), and a right
    press closes them and goes on.
  - Keys go to the deepest menu (`HandleNavigationKey`). Left and Right are taken only when they close or open a
    submenu, so a field's text box under its list keeps them. Typed characters search the deepest menu and move its
    highlight, choosing nothing (see "Type-ahead").
  - The root is one `Dropdown` kept for the controller's life. A submenu is taken from the element pool when it opens
    and added to the `ContextMenu` layer last, so it draws and is hit above its parent. A closed submenu is hidden at
    once and taken out of the layer and returned to the pool when the next menu opens -- never inside the click that
    closed it, which may still be running in one of its rows. Opening one rebuilds only it, never the menu whose row
    was chosen, so nothing waits a frame.
- **The target a menu is open for.** A context menu may name the element its options act on
  (`ContextMenuController.Open(..., target)`, `DropdownController.OpenAt`), and `IsOpenFor(element)` is true until the
  menu closes, however it closes (an option, Escape, light dismiss, another list opening), or the element is closed
  (its `PoolReturnCount` moved, so a pooled instance's next use is never the target). The target draws its highlight
  from that -- never a flag set on open and cleared on close: an inventory cell reads it each update
  (`InventoryGridContent.UpdateSelection` -> `InventoryItemStackCell.IsContextMenuTarget`), a hotbar slot as it draws
  (`HotbarContent.AddSlotHighlights`). The look is `GridCellHighlights.ContextMenuTarget` (`WindowPalette.ContextMenuTargetGlow`,
  sky blue, inside and out), shown over selection (gold) and hover (white). A grid that rebuilds its cells while the
  menu is open moves it to the new cell showing the same stack (`ContextMenuController.Retarget`), or highlights none
  when the stack is gone.
- **Everything showing the same stack highlights with it.** An element that shows item stacks is `IShowsItemStacks`
  (`ShowsStack(entity, stack)`): an inventory cell its stack, and a hotbar slot the player's stack it is bound to. A cell or slot
  highlights when the menu was opened for it or its target shows a stack it shows (`ContextMenuItemStacks.IsAbout`,
  through `ContextMenuController.Target`): a cell's menu lights the hotbar slots bound to its stack and that stack's
  cell in every other grid (another tab), a slot's menu lights every cell of its stack.
