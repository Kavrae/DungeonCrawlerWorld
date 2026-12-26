# Tab order (2026-12-01)

Tab from a focused control often went to the window's first control instead of the next one, for four reasons:

- **A press changed the order.** It raised the nearest `Window` to the end of its parent's child list, so a clicked text
  box became the last tab stop. `Element.RaiseToFront` now moves only an element the user can move or resize, and never
  in a tiled parent. `UiInputController.RaiseToFront` offers it to what was hit and every element above, so a press
  inside a movable child raises that child. A fixed child keeps its place in the draw order too.
- **Focus went past the control.** `SetFocus` goes from a container to its first focusable child, and it treated a
  button, toggle or filter button as a container, so its `Label` got the focus. Now a tab stop keeps the focus itself,
  and a `Label` never takes it, so Tab into a window and Enter in a text box skip captions. A press on a plain label
  clears focus, as a press on an icon does.
- **Some controls take focus but aren't tab stops.** Tab from a read-only text box or a `ListView` changed windows.
  `Element.IsTabStart` (every tab stop, plus those two) is where Tab can move on from. `CollectTabStops` takes the
  focused control as `start`, which puts it in its own place among the tab stops. Tab still skips both, and from the
  map or a plain window it still changes windows.
- **A click on a `ToggleList` toggle cleared focus.** It now focuses the toggle. A `GridControl`'s toggles still don't
  take focus from a click: the first focusable control in a game window's grid row must stay its search box.

A click on a button still leaves focus where it was, so Tab goes on from there.

Tests: `ControlGalleryTabTests` (clicks every tab stop a click can focus, with Tab and Shift+Tab from each, and walks
them all) and `RaiseToFrontTests`.
