# Standard widget set: a radio group and a slider

For the TODO item "Standard widget set" (Presentation). Status: **proposed, nothing built**. Written 2026-12-26 against commit `4d04637f`, from
reading the code, not from running it.

Build two UIEngine controls, `RadioGroup` and `Slider`. Everything else the entry asks for exists already or belongs with a feature that isn't
designed yet.

## What the entry asks for, and what is left

| Asked for | Today | This plan |
|---|---|---|
| Checkbox | `Toggle`, `ToggleList` | Done |
| Dropdown | `DropdownField`, `SearchableChoiceField`, `MultiChoiceField` | Done |
| List box | `ListView`, `ListEditor`, `FolderedList` | Done |
| Radio buttons | None | **Phase 1** |
| Slider | None | **Phase 2** |
| Tree view | None; `FolderedList` is one level deep | Left to "Workshop tag selection" (decision 1) |
| List and grid controls for hotbar, equipment and stats windows | `GridControl` and the item grids; equipment doesn't exist | Left to those windows |

Three other entries point at this one:

- **Options menu** needs the radio group, for Activation Style and Default Targeting Mode. This plan unblocks it.
- **Keybindings page** needs "something list-like", which `ListView` already is. It still waits for the options menu and input actions.
- **Grid cell reorder** says it is blocked on this, but no control here would help. Dragging cells works already. What's missing is an order to
  save, because the grid always sorts by name, newest and so on. It belongs with "Drag-and-drop reorder" and the sort entries.

Neither control has a user in the game or the Workshop yet. Until the options menu exists, they are seen only in the Workshop's Controls tab.

## Decisions to confirm

1. **No tree view now.** Its one known user is the Workshop's tag popup, which needs checkboxes in the tree, parent and child rules, and a search
   that keeps ancestors visible. A tree built before that would have to guess at all three.
2. **Build the slider now, though its users come later** (audio volumes, perhaps screen shake). It is small, and it is the only other control the
   entry names. The alternative is to stop after Phase 1 and build it with Audio.
3. **The mouse wheel never changes a slider; it scrolls the page.** Otherwise, scrolling the options menu would change whichever setting passed
   under the pointer. This differs from `NumericField`, which steps on the wheel, and that stays as it is.
4. **Pressing the slider's track moves the thumb there, and the same press goes on dragging it.** The alternative, a page step per click as our
   scrollbars do, takes several clicks to reach a value.
5. **Tab stops once on a radio group, at the chosen option. The arrow keys choose the next or previous one**, wrapping at the ends and skipping disabled
   options. This is the standard for radio buttons, but differs from `ToggleList`, where Tab visits every checkbox.
6. **A radio group always has one option chosen.** There is no "none" state, and clicking the chosen option does nothing.

## Phase 1: radio group

### `RadioGroup` and `RadioButton` (`Cadence/UIEngine/UI`)

```csharp
public sealed record RadioOption(FormattedText Label, FormattedText? Tooltip = null, bool Enabled = true);

group.Configure(options, selectedIndex, labelColor, markColor, rowHeight);   // before Initialize
group.SelectedIndex;
group.SetSelectedIndex(index);        // shows it, raises nothing
group.SelectionChanged += index => ...
```

- `RadioGroup` is a column of `RadioButton`s and the only thing that changes which is chosen. A button reports being chosen and never sets itself.
  `Configure` throws on an empty list or an index outside it.
- `RadioButton` is a `PressableElement`, so a click on the circle or the text is one path. The option's tooltip is set on the button and so covers
  both, as the options menu entry asks.
- **Shared with `Toggle`:** a mark on the left, a label after it, a focus ring around the mark, and dimming when disabled. Move that into an abstract
  `MarkedChoiceElement : PressableElement` which both derive from. `Toggle`'s public members, look and constants don't change, so its users don't either.
- **Look:** a circle the size of a checkbox, with a dot when chosen, from `StrokeRenderer.FillCircle` and `CircleOutline`. A filled circle is 48 quads,
  fine for a handful of options.

### Keyboard and focus

- `RadioButton.IsTabStop` is true only for the chosen option, or the first enabled one if the chosen one is disabled. `IsTabStart` is true for every
  enabled one, because a press can focus an option and be released elsewhere without choosing it. Tab must still leave from there.
- Up/Left and Down/Right choose and move focus with `RequestFocus`. Space chooses the focused option.
- **Input controller change:** the tooltip shown for keyboard focus is tied to the Tab key only (`_keyboardFocusedElement`), so arrowing to an option would
  show none. `OnFocusedElementRequestedFocus` must record it too. Its only other user is a text box passing focus on after Enter.

### Tests and checks

New `Tests/UIEngine/RadioGroupTests`: a click on circle or text chooses and raises once; the chosen option raises nothing; `SetSelectedIndex` is silent; arrows wrap and skip
disabled options; one tab stop; Tab after a press released elsewhere; the tooltip by pointer, Tab and arrow; a bad index throws; reuse from the pool.

Rows in the Controls tab (Choice group): a plain group with tooltips, and one with a disabled option.

Check in the Workshop's Controls tab:
- [ ] The circle and dot look round and sit level with the text, beside the existing toggles.
- [ ] Clicking the text or the circle chooses the option, and hovering either shows its tooltip.
- [ ] Tab enters the group once and leaves it. The arrows move the choice, wrap, and skip the disabled option.
- [ ] Toggles, toggle lists, menu checkboxes and the inspector's checkboxes look and work as before.

## Phase 2: slider

### `Slider` (`Cadence/UIEngine/UI`)

```csharp
slider.Configure(value, minimum, maximum, step, formatValue);   // formatValue: 0.8 -> "80%"; null shows no text
slider.Value;
slider.SetValue(value);               // shows it, raises nothing
slider.ValueChanged += value => ...    // every change, dragging included: the volume heard while dragging
slider.ValueCommitted += value => ...  // once per drag or key press: when to save it, or make an undo step
```

- Horizontal only: a track filled up to a bevelled thumb, with the value's text at the right. That text's space is measured once from the minimum's and
  maximum's text, so the track doesn't change length while dragging. The text is rebuilt only when the value changes.
- Values snap to `minimum + n * step`, and the maximum can always be reached even when the steps don't land on it. This is a small pure type, `SliderScale` (value to
  pixel and back), tested without a window.
- A drag uses the existing `IsPointerDragHandleAt` and `OnPointerDragAction` hooks, as `SplitPane` does. A press on the thumb keeps its offset
  from the pointer, so the thumb doesn't jump. A press on the track jumps there. A drag that ends where it began commits nothing.
- Keys: arrows one step, Page Up/Down a tenth of the range (at least one step), Home and End the limits. Arrows and pages repeat while held, and
  commit once, on release or when focus leaves.
- Disabled: dimmed, not a drag handle, and not a tab stop.

### Changes outside the slider

1. **A pointer drag doesn't focus what it drags.** `HandleMousePress` calls `SetFocus` only for ordinary clicks. It should also do so when the dragged
   element is a tab stop. `SplitPane` isn't one, so it doesn't change.
2. **Key repeat lives inside `TextBox`** (`ShouldFire` and its held-frame table). Move it into a small `KeyRepeat` class both use, with the same timing.
3. **The slider must claim its keys in `OnKeyPressAction`** as well as acting on them in `OnHotkeysAction`. Otherwise Home and End would go on to the
   Workshop inspector, which uses them to jump between fields.
4. **A dragged element that closes mid-drag is still sent the drag.** `HandleMouseDrag` has no `PoolReturnCount` check, unlike focus and held presses, so an instance
   reused from the pool could be moved by the old drag. Escape can close an options menu mid-drag, so add the check for pointer drags. Closing commits the last
   value shown, so what the player heard is what is saved.

### Tests and checks

New `SliderScaleTests`: snapping, uneven steps, limits, value to pixel and back, a zero-width track, and minimum equal to maximum.

New `SliderTests`: press on thumb and on track; many changes but one commit per drag; a drag past either end; keys and repeat; focus on press; wheel scrolls the
parent; disabled; closing mid-drag; `SetValue` is silent. The existing `TextBox` tests cover the `KeyRepeat` move.

Rows in the Controls tab (Choice group): a percentage, a coarse slider with 5 steps, one without text, and a disabled one.

Check in the Workshop's Controls tab:
- [ ] Dragging feels smooth, and the thumb doesn't jump when picked up by its edge.
- [ ] A press on the track moves the thumb there and keeps dragging, including with the pointer outside the slider.
- [ ] Scrolling the page over a slider scrolls the page.
- [ ] Tab reaches it, held arrows repeat, and Home and End go to the limits.
- [ ] Held arrows and Backspace in a text box repeat as before.
- [ ] The splitter between panes drags as before.

## Phase 3: close out

- Notes: a new `ImplementationNotes/radio-group-and-slider.md`, indexed, plus the two controls in `workshop-controls-tab.md`. One line in
  `Cadence/UIEngine/CLAUDE.md` naming the controls, the group's single tab stop, and that the wheel never changes a slider.
- `TODO.md`:
  - remove "Standard widget set";
  - take radio buttons and the slider out of "Missing controls" in "UIEngine controls", where the tree view stays, pointing at "Workshop tag selection";
  - in "Options menu", say the radio group exists;
  - in "Keybindings page", drop the dependency on this entry;
  - in "Inventory management -- grid cell reorder", replace "blocked on Standard widget set" with a saved custom order and "Drag-and-drop reorder".
- Delete this plan.

Each phase ends with a build, the full test runs (`Tests` and `Workshop.Tests`) and your check before the next starts. No benchmark is needed: neither
control is drawn during play.

## Not included

- The options menu and its settings.
- The other missing controls in "UIEngine controls": progress and busy indicators, a tab strip, a date picker, a status bar, toolbar overflow.
- Vertical or two-thumb sliders, tick marks, and typing an exact value into a slider (`NumericField` does that).
- `FieldRow` kinds for either control. The inspector's choices already use a dropdown, and most of its numbers have no natural range.
