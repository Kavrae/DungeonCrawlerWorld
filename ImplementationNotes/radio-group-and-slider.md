# Radio group and slider (2026-12-28)

Two UIEngine controls built ahead of the options menu, their first user. Both are in the Workshop's Controls tab, under Choice.

## Radio group

- **`RadioGroup` holds the choice; a `RadioButton` only asks for it.** One option is always chosen: `Configure` and `SetSelectedIndex` throw
  for an index that names none. `SelectionChanged` is raised only when the player chooses another option, `SetSelectedIndex` raises nothing.
- **Tab stops once on a group**, at the chosen option (`TabStopIndex`; the first enabled one while the chosen one is disabled), and the arrows
  choose and focus the next enabled option, wrapping. This is the standard for radio buttons and differs from `ToggleList`, where Tab visits
  every checkbox. Every enabled option is a tab start, since the owner may move the choice while another option has focus; Tab from it
  passes over the rest of its group (`Element.SharesTabStopWith`). Focus given to the group itself goes to the same option (`Element.FocusTarget`).
- **An option's tooltip is set on its button**, so its circle and its label both show it, and so does an arrow that reaches it.
- **`MarkedChoiceElement`** is what `Toggle` and `RadioButton` share: the mark at the left, the label after it, the focus border around the
  mark alone, and dimming while disabled.
- **The circle is drawn in opaque colours only.** `StrokeRenderer.FillCircle` is 48 overlapping slivers, which would show through each other,
  so a hovered or disabled colour is worked out over its background first.

## Slider

- **`ValueChanged` follows every change; `ValueCommitted` is what to save**, or make an undo step of. A gesture commits once, and only a value
  that differs from the last one settled on: a drag or a held key at its release, each turn of the wheel, focus leaving, and the slider closing.
- **An owner may pass each change back through `SetValue`, or a value it allows instead**: until the gesture ends nothing it sets counts as
  settled, or the drag's release would commit nothing. Focus leaving during a drag commits nothing either; the release does.
- **A release moves what is dragged one last time**, since the pointer can move on the frame the button comes up.
- **The wheel over a slider steps it**, focused or not, as it does a `NumericField` (decided over letting the page scroll). At a limit the
  slider still takes the wheel, so the page doesn't start scrolling there; a disabled one leaves it to the page.
- **A press on the track moves the thumb there and goes on dragging it**; a press on the thumb keeps where it was picked up, so it doesn't jump.
- **`SliderScale`** has the values: the minimum plus whole steps, and the maximum even when the steps miss it. Values are rounded to 10 places,
  so steps of 0.1 don't drift.
- **The value's text keeps the space of the wider limit's text**, so the track never changes length while dragging. Give every value as many
  decimal places as the limits.

## What changed around them

- **A press that starts a pointer drag focuses the control**, when it is a tab stop. A `SplitPane` isn't one, so its splitter takes no focus.
- **`KeyRepeat`** is the held-key timing `TextBox` had to itself. A control that acts on held keys in `OnHotkeysAction` also claims them in
  `OnKeyPressAction`, or they go on to what holds it: Home and End would move between the Workshop inspector's fields.
- **`Element.OnClosing`** runs as an element closes, however it is closed, while its events still have subscribers. `OnClosed` is too late to
  raise anything, and a closing control isn't told it lost focus (`UiInputController.RedirectFocusAwayFrom`).
- **A keyboard tooltip ends once the pointer is used** ("Keyboard and editing basics for UIEngine controls").

No tree view was built. Its one known user is the Workshop's tag popup (TODO "Workshop tag selection: a popup with checkboxes"), whose
checkboxes, parent and child rules and search decide what it has to do.
A slider is horizontal with one thumb and no tick marks, and an exact value is typed into a `NumericField` instead.

Tests: `RadioGroupTests`, `SliderTests`, `SliderScaleTests`, `ElementTooltipTests`.
