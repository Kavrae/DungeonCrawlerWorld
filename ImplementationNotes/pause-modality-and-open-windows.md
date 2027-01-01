# Pause modality and open windows

## Pause modality

`UiLayerStack`'s "menu mode" already implements the generalized modal concept TODO.md's old "Pause
modality" item asked for (input-block + dim for any window that opts in, reusable with zero new
GameLoop code) -- built in a past session, just never reflected back into the TODO text.

- `IsMenuModeActive` (`_menuWindows.Count > 0`) is what `GameLoop.Update` reads:
  `!(MapWindow.IsPaused || Layers.IsMenuModeActive)`. `NotificationCenter.HasBlockingNotification` and
  the old `Inventory.IsAnyWindowOpen` still exist but neither is read by `GameLoop` anymore.
- `OpenMenuWindow(window)`/`CloseMenuWindow(window)` -- any window opts in with one call each way.
  4 consumers: `NotificationCenter` (System notifications), `WindowLifecycle<T>.Open` (Inventory,
  Ability Score, the options menu and its Settings window). A future Equipment window needs zero new modality code.
- Input blocking, gated by `IsMenuModeActive`: mouse (`TryHitTestInteraction` -- only ContextMenu tier,
  open menu windows, `User`/`Tooltip`, and `MarkMenuModeExempt` elements are reachable), keyboard
  (`TryGetKeyboardElement` via `IsReachableDuringMenuMode`: presses and held keys alike), Escape (`BroadcastToElements` sweep
  skipped).
- Dim: `MenuModeDimRenderer.Draw` -- one `Color.Black * 0.55f` full-viewport quad, drawn by
  `UiLayerHost.Draw` right before `Layers.BottommostMenuWindow`.
- `MarkMenuModeExempt(element)`: 4 call sites -- hotbar window, Notification folder tile, Inventory
  folder tile, Health window's opening button (persistent HUD entry points that must stay reachable).

**Design decisions (not gaps):**
1. Menu mode is menu-vs-everything-else, not menu-window-vs-menu-window -- multiple menu windows (e.g.
   Inventory + Ability Scores) stay independently clickable. Deliberate; a future window needing true
   exclusivity needs its own mechanism.
2. Escape only dismisses the topmost menu window (`TopmostMenuWindow`, raise-to-front order) -- the one
   place menu-window exclusivity does apply. An Escape that cancelled and closed nothing goes to
   `IUiInputHandler.OnEscapeUnused` (the options menu), so `Element.OnEscapeAction` must return whether
   it did something; holding that press closes nothing, or it would close what it opened.
3. `MapWindow.IsPaused` (Space) stays separate and non-dimming -- a tactical freeze, not "a panel is
   open"; conflating the two would block using the hotbar/inventory while paused.
4. No `UiLayer` tier that can be hit is needed above `ContextMenu` for menu mode -- every menu window is treated
   equally.

**Test coverage**: `Tests/Presentation/UiLayerStackTests.cs` + additions to `UiInputControllerTests.cs`
are the first dedicated coverage (previously one incidental test touched any of this).

## Windows that stay open through input

Arming or using an action, an item or a drop (`ActionTargetingController`) closes every closable
window so none blocks targeting on the map. A window that watches the game run (Diagnostics, F3) is
most worth seeing at exactly that moment, so it opts out.

- The window declares it: `ElementChromeOptions.StaysOpenWhenInputClearsWindows` ->
  `Window.StaysOpenWhenInputClearsWindows`, reset on every `Build` like the other chrome flags, so a
  pooled window never inherits it. First consumer: `DiagnosticsWindowController`. No call site names a
  window.
- Each sweep states why it runs: `UiLayerStack.CloseAllClosableWindows(ClosableWindowSweep)`.
  `ForInput` (every `ActionTargetingController` sweep) leaves exempt windows open; `Everything`
  (Escape held, `UiInputController`) closes them -- the player asked for everything closed.
- A window's right-click "Close All" (`DynamicHudContextMenus`) is its own DynamicHud-only loop and
  closes exempt windows too, for the same reason.
- An exempt window still closes from its close button, its hotkey and a single Escape
  (`CloseTopmostClosableWindow` ignores the flag).
