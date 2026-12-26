# Layout passes: what a move, a scroll and a close cost (2026-11-11)

From a review of UIEngine for frame rate. Tests: `LayoutPassEfficiencyTests`.
- **A move arranges, it does not measure.** `SetRelativePosition` does nothing for the position the
  element already has, and otherwise arranges the subtree and tells the parent
  (`OnChildLayoutChanged`). It measures only when the move changed the space offered to the element
  (`OfferedAvailableSize`): a child of a parent that doesn't scroll is offered what is left past its
  position, so moving it can still clamp it. A root and a scrolling parent's child never re-measure
  on a move. Before, a window drag measured the whole window every held frame, mouse moving or not.
  - `SetSize` is still the way to force a re-measure after a chrome setter.
- **Wrapped text is kept** (`TextWindow._wrappedText`, `TextBox._wrappedLines`, `_widestLineWidth`,
  `Window._titleTextSize`) until the text, font or width changes, so a measure that changes none of
  them wraps and measures nothing. `TextBox` keeps `_lineSpans` with the wrap that filled it.
- **A scroll range that leaves the offset where it is arranges nothing.** `SetMaxScrollOffset`
  recalculates only the scrollbar rectangles then; `ScrollBy` returns when the clamped offset is
  unchanged. Before, every measure of a scrolling element arranged its subtree part-way through the
  measure, once a settle pass, nested scrollers multiplying it.
- **Closing several children lays the parent out once.** `ElementPoolService.CloseAllChildren` pools
  each child and takes it out of the parent's list in the same step
  (`Element.DetachChildWithoutLayout`), then tells the parent once (`OnChildrenDetached`), in a
  `finally` so a throw part-way still reports what left. A parent that is itself closing is not laid
  out at all. The pool's reset hides an element with `HideForPool`, which tells no parent: the
  `IsVisible` setter used to lay the parent out a second time for every child closed.
  - No child can be left behind: a child is detached exactly when it was pooled by this call or is
    already in the pool, and the pooled set still stops a second return.
- **A scrolling element draws only the children inside its clip** (`Element.DrawsWithin`: the child's
  rectangle grown by an exterior glow's reach). Anything a child draws further outside its own
  rectangle than that is not drawn while the child itself is out of view.
- **Ink centres are found by reference first** (`FontStashTextMeasurer`: 256 slots by object
  identity, then the dictionary by content) and the dictionary is emptied at
  `MaximumKeptInkCenters`, since centred text that keeps changing was kept for the session.
- **Not changed:** `Element.TreeVersion` is still one process-wide counter, so any child added,
  removed, shown or hidden anywhere re-tests what is under a still cursor. Narrowing it to changes
  under the cursor needs the cursor's position inside the element tree.
