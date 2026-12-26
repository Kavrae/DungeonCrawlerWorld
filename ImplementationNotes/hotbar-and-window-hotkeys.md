# Hotbar and window hotkeys

## Move inventory items to hotbar

`ItemHotkeyBindingComponent` + `ItemActivationSystem`/`ActionTargetingController` arm/target/
confirm/double-tap path, keyed by `StackInstanceId`. Click-and-drag assignment from the grid landed too.

## Global U/I/O window-toggle hotkeys landed

A `KeyPressInputHandler` per key, registered in `ShellBootstrapper` (was `UiInputController.HandleWindowToggleHotkeys`) -- U/I/O toggle Health/Inventory/Ability Score,
unconditional/edge-triggered like Tab/Escape/F12, gated on `!IsTextBoxFocused` since (unlike those)
they're printable characters. Each controller (`HealthWindowController`/`InventoryWindowController`/
`AbilityScoreWindowController`) got a new public `Toggle*Window()` wrapping its existing private
`WindowLifecycle.Toggle()`. The three HUD-trigger buttons were resized to match `HotbarContent.SlotSize`
(`HealthWindowChrome`/`InventoryChrome`/`AbilityScoreChrome.ButtonSize`, all now one shared constant
instead of three independent `HudChrome.EntrySize.Y` copies) and each grew a hotbar-style corner
`HotkeyLabel` overlay (`ButtonOptions.HotkeyLabel`, drawn via the same `ContrastTextRenderer` hotbar
slots already use, sized off a new `FontChrome.ButtonHotkeyLabelFontFraction`).
