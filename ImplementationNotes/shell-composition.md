# Shell composition cleanup: GameSession, views, commands, and the item-window coordinator

Landed 2026-09-29 in six phases. `ShellBootstrapper.Build` had
grown to ~250 lines of game rules, window-to-window wiring and admin setters, and constructor lists
kept growing because Game's API was static functions taking `ComponentManager` plus catalogs, bus and
player, so every UI element that read or acted carried all of them. See the `CLAUDE.md` files of
`DungeonCrawlerWorld/Game` and `DungeonCrawlerWorld/Presentation` for the resulting rules. Headless seed-1 fingerprint unchanged
(`93B326D0E3582C70`) across every phase.

- **`GameSession` replaces `GameBootstrapResult`**, built by name from the build's `GameModuleContext`
  -- three positional bundles (context, bootstrap result, world session) had re-listed the same fields.
  `GameModuleContext` isn't exposed: it carries build-phase surface (registries still being filled,
  `MathUtility`, `EntityMoveSync`). `WorldSessionContext` dropped from 22 fields to 4.
- **Achievement loot-box claims live in `AchievementModule`**, fired by an immediate (not buffered)
  `AchievementNotificationDismissedEvent`: buffered events drain in the simulation, which doesn't run
  while paused or in menu mode, so a buffered claim could miss an inventory opened straight away.
- **`AdminTools`** (`Game.Admin`) holds every Admin Mode command set; `MapWindow` takes
  `AdminContextMenuOptions` as a required dependency instead of four nullable setters. The F12 toggle,
  the title sync and `GlobalState.IsAdminModeOn` display reads were left where they were.
- **Commands and views are per-session instance services over the static rules**, which stay the
  implementation because systems call them with their own pools; a service method is the static call
  with its pools bound, not a shim. Services are built by `GameBootstrapper` from built-in pools, not
  module-registered -- a module-registered service (a mod replacing `ShopCommands`) can come later
  without changing callers. `PlayerInputBuffer` moved into Game as `PlayerCommands` (it holds gameplay
  input rules: expiry, stagger drop, dodge steps); `HotbarContent`'s binding rules moved into
  `HotkeyBindingCommands`, except the Expansion-slot lock, which stays a Presentation drop-target rule.
- **Presentation types take the specific services they use**, except composition points: the item
  windows, grid and currency row share `InventoryServices` (seven services each otherwise), and
  `ShellServices` goes only to `ElementFactoryRegistry` and `ItemWindowCoordinator`. Tests build them
  with `TestInventoryServices.Over` and `TestUiInputController.Create` (the old argument lists).
- **The architecture test bans the store, not component values.** Banning `*Component` values would
  have needed stand-in structs across most of Presentation; views return component copies (a stack,
  a modifier). It scans the whole Presentation assembly, not a list, so new code can't regress;
  `InspectionWindowContent` and `DiagnosticsWindow` are exempt by name (`MapTintGrid` was until the aura field replaced it).
- **Two writes found while moving reads:** the loot window wrote `LootedComponent` directly (now
  `LootCommands.MarkLooted`), and Escape cancelled a windup with raw pools (now
  `PlayerCommands.TryCancelWindup(now)`).
- **`ItemWindowCoordinator`** (Presentation) builds the item-window controllers and holds the rules
  between them; it had no tests while it lived in the exe. `ItemWindowCoordinatorTests` drive it
  through `MapWindow`'s loot/shop click entry points, a grid's item click and `ReleaseEntity`, using
  `TestMapWindows` (the `MapWindow` builder, moved out of `MapWindowTests`). A `PresentationContext`
  needs a GraphicsDevice (`SpriteBatch`), so tests can't reuse `ElementFactoryRegistry`; they register
  the element factories they need.
- **`PointerState`** replaced the late-bound `Func`s that fed cursor text and the drag ghost, and the
  public drag properties `UiInputController` exposed only for them.
- **Found live in between: a bought item the player already carried couldn't be put on the hotbar.**
  A purchase moved the shop's stack verbatim, the grid folded the two stacks into one cell with no
  single `StackInstanceId`, and the hotbar refused those. Completed purchases merge since (see "Shops"),
  and grids no longer fold stacks (see "One cell per stack").
