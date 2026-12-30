# Text input

## Text input + Text Input Enhanced Features

- `TextBox : TextWindow` (reuses wrap/scroll/draw). Two input hooks: `OnTextInputAction` (typed
  chars, via FNA `TextInputEXT.TextInput`) and `OnKeyPressAction` (every caret and editing key, Enter, and
  Shift+Enter for multiline). `TextSubmitted` event; auto-focus-redirect into a window's first TextBox
  (`Window.NextTextBoxAfter`).
- Enhanced: cursor-addressable editing, arrow-nav (incl. word/line jump), click/double/triple-click
  select + drag-select, blinking caret, full selection (Ctrl+A, word-delete), Ctrl+C/X/V clipboard,
  key-repeat, I-beam cursor, single-line horizontal clip-scroll.
- Not landed: undo/redo, TextBox context menu wiring -- see TODO.md.
- First consumer: quest-composer popup (`GameShellBootstrapper.OpenQuestComposer`) -- **TEMPORARY**,
  keep until a real second TextBox consumer exists (per project memory).

## Text copy to clipboard

Resolved via Ctrl+C/X (Text Input Enhanced Features), not click-to-copy (rejected -- too easy to
trigger by accident, conflicts with `TextWindow.OnContentClickAction` firing before `Clicked`).

## Investigate TextWindow draw cost

Root cause: every `NotificationCenter` popup built `CanUserScrollVertical = true` unconditionally ->
`RequiresContentViewport` true -> 2x SpriteBatch End/Begin + Viewport/Scissor swap per popup per frame
regardless of overflow, flushing the whole frame's batch early. Fixed: (1) `Element.Draw`'s
child-scissor pass only runs when `_children.Count > 0`; (2) `NotificationCenter.ShowActive` turns
scrolling back off post-`Initialize()` if `MaxScrollOffset` is 0.
