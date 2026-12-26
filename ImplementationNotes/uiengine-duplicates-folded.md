# UIEngine duplicates folded together (2026-11-11)

From the review behind "Layout passes".
- **`Element.Enabled`** is on every element, true from each `Build`. `Element` does nothing with it:
  each element decides what disabled means. `Button`, `Toggle` and `TextBox` behave as they did
  (greyed, never hit-tested); no other element reads it yet.
- **One glow type, held twice** (`ElementGlow`: on/off, colour, mode, animation, pulse clock, `Draw`):
  the border glow and the overlay glow. `Element`'s `SetGlow`/`SetOverlayGlow` surface is unchanged.
- **`Viewport` and `CameraTransform` are gone.** `ContentDrawOrigin` is the content rectangle's corner
  less the scroll, which is all either was read for.
- **One walk into the children** (`Element.HitTestInsideChrome`): the resize band asks it for a
  scrollbar instead of a second walk (`TryHitTestScrollbar`, removed). The band now gives way only to
  a scrollbar that is the topmost thing there, not one under a covering sibling.
- **Walking up the parents** is `Element.FirstSelfOrAncestor(state, matches)` and
  `Element.RootElement`. `OfferMouseWheel`, `TryDispatchDoubleClick` and `FindDropTarget` keep their
  own loops: each stops for two different reasons or returns something other than the element.
- **`Element.ScrollIntoView(top, bottom, pinnedTopHeight)`** is what `Dropdown` and `ListView` each
  had a copy of.
- **`PopupOwnership`** is the owner-checked show and hide the tooltip, the cursor's held message and
  the cursor's label each need.
- **`CursorTextContent` is everything written at the cursor**: the brief message, the held message
  (`ShowPersistent(owner, text)` / `HidePersistent(owner)`, now owner-checked) and the label above
  the cursor (`ShowLabel` / `HideLabel`, which was `CursorLabelContent`). One User-tier window hosts
  it, not two. A brief message is drawn over a held one while it lasts, then the held one returns; neither ends
  the other.
- **`TooltipRowBlock`** is the rows a tooltip shows with what was measured from them; `Tooltip` and
  `TooltipRowsElement` each hold one. A row of one text widens the popup up to its limit, then wraps inside it.
- **`SeparatorBar` is `TextDivider.ConfigureAsLine`**: a divider with no label is one unbroken line.
- **A solid rectangle is `FillRectangle` on the draw target.** `ISpriteDrawTarget` has
  `FillRectangle(rectangle, colour, style)` and a turned form for lines; `SpriteEffectBatch` brings
  its own white texel. No helper takes a `Texture2D unitRectangle`, `UiRenderService.UnitRectangle`
  is gone and a host no longer makes the texture. Every static drawing helper takes any
  `ISpriteDrawTarget` (`BorderRenderer`, `ResourceBarRenderer`, `SparklineRenderer`, `CrossRenderer`,
  `BorderedBoxRenderer`, `GridSquareRenderer`, `MenuModeDimRenderer` took the batch itself).
- **Left as they are, on purpose:**
  - **Title buttons stay a list of their own on `Window`.** As children they would sit in the content
    area: scrolled, clipped, counted in the scroll range and a WrapContent size, tiled, and closed by
    every `CloseAllChildren(host)` that rebuilds content. Exempting them from all of that is what the
    separate list already is.
  - **Two centring rules.** A glyph in a box is centred on its ink (`GetCenteredPosition`); text read
    as a line is centred on the font's line height so its baseline holds whatever it says
    (`GetLineCenteredPosition`, which the bar value text now shares with the left and right rules).
  - **`TextSizeCache` and the measurer's ink centres.** A site that owns state keeps one size beside
    it (the `KeyedCache` rule); `LabelRenderer.DrawCentered` is static with nowhere to keep one, so
    its answers live on the font's measurer.
