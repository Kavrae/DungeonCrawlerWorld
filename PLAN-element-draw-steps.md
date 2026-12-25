# Plan: Every element draws its chrome through Element's own steps

**Status:** complete 2026-12-25; every phase built, and Phases 1, 2, 3 and 5 checked in game. Phase 4 measured no cost past the spread between runs (IMPLEMENTATION-NOTES "Element draw steps"). From TODO.md "Separate the drawing of
backgrounds, borders, content and titles across UI elements".

## Goal

`Element.Draw` alone decides what is drawn over what. A control or cell says what its background, border, highlights and focus mark
are, and its own `DrawContent` draws only its content: an icon, text, a checkbox.

## Today

What the code shows, where it differs from the TODO item or adds to it:

- **The order needs no change.** The border, header and background fill separate rectangles, and a fade outward stays clear of the
  element it surrounds. So drawing the border first or last looks the same. The overlay glow covers the content area, which leaves out
  the scrollbars.
- **Six controls override `Draw`, all for the same focus border**: `TextBox`, `DropdownField`, `MultiChoiceField`,
  `ListFilterButton`, `Button` and `Toggle`. No other element overrides it.
- **That override has a bug.** `Element.Draw` returns early for a hidden element, but the override then draws the focus border anyway.
  Hiding a control doesn't take focus from it, so a focused control that is hidden leaves its gold border on screen.
- **Stacked glows are never held; they are worked out from state at each draw** (hovered, selected, menu open, armed). The glows that
  are held (`SetGlow`, `SetOverlayGlow`: notifications, tooltips, ability columns) never stack.
- **The same pair, a fade inward and one outward in one colour, is written out six times**: twice in `GridSquareRenderer`, twice in
  `HotbarContent`, and once each in `InventoryItemStackCell` and `ActionCell`.
- **Three elements the TODO item doesn't list draw their own chrome too**: `ActionCell` (a copy of the inventory cell's base, state and
  compare drawing), `CurrencyElement`, and the ability score header and rows (their hover fill).
- **A border doesn't take clicks.** `Element.HandleClick` accepts only points inside the border, so the outermost pixel of a button or
  an inventory cell does nothing. A hotbar slot avoids this only because it draws its own border.
- **`SpriteSheetView` keeps its background when it returns to the pool**, so the Sheets inspector can open with the shade last chosen in
  the Sprites tab.

## Decisions

### 1. The order stays, with three places added

| Step | Drawn | Said by |
|---|---|---|
| 1 | Border | the border options, `BorderOpacity` (new) |
| 2 | Glow around the element | `SetGlow` |
| 3 | Header fill, then the header | `HeaderBackgroundColor` (new), `DrawHeader` |
| 4 | Background | `ContentBackgroundColor` |
| 5 | **Highlights under the content** (new) | `AddHighlightsUnderContent` |
| 6 | Content, then children | `DrawContent` |
| 7 | Overlay fill, overlay glow, **highlights over the content** (new) | `OverlayFillColor`, `SetOverlayGlow`, `AddHighlightsOverContent` |
| 8 | **Labels over the highlights** (new) | `DrawLabels` |
| 9 | Scrollbars, tooltip indicator | as now |
| 10 | **Focus border** (moved here) | `FocusBorderRectangle` (new) |

- Scrollbars stay above the overlays, not below as the TODO item has it: a wash over a scrollbar would make it harder to read and grab.
- `DrawLabels` is for text that must stay readable under any highlight. It draws in the same local coordinates and clip as `DrawContent`,
  and only for an element that says it has labels (`HasLabels`, false by default), so the others skip it.
- **`Element.Draw` stops being virtual** once the six overrides are gone. The compiler then keeps every element to these steps.

### 2. Highlights are asked for at each draw, not held

- `ElementHighlight` is a small value: a fill, an outline or a glow, with its colour and strength.
- An element adds its highlights to a list the render service owns and reuses. Nothing is allocated per frame, an element holds no
  extra state, and nothing can be left over in the pool.
- This replaces the TODO item's list of held glow layers. That would need every hover and selection change copied into it, with a stale
  glow wherever one was missed.
- `SetGlow` and `SetOverlayGlow` stay for a glow that is switched on once or pulses, since a pulse needs its clock.
- Because highlights are data, tests can check them with no graphics device.

### 3. Where a highlight sits

- Fills, outlines and inward fades cover the area inside the border. Outward fades start at the element's outer edge.
- The border therefore stays crisp under a glow. Today a selected cell's glow tints its 1 px border, and an armed slot's its 2 px one.
- `GlowMode` gains `InteriorAndExteriorFade`, which replaces the six pairs.

### 4. What moves

| Element | Moves to a step | Stays its own content |
|---|---|---|
| The six focusable controls | Focus border; `Toggle` gives its checkbox's rectangle | |
| `Button`, `ListFilterButton` | Hover highlight, once in `PressableElement` | |
| `Window`, `Folder` | Header fill | Title, buttons, icon |
| Inventory, shop, trade and action cells | Base, hover, selected, menu and compare highlights, from one shared helper | Icon, rarity frame, numbers, key |
| `CurrencyElement` | Base, hover | Text, icon |
| Ability score header and rows | Hover fill | Text |
| `EmptyTradeSlotCell` | Its glow, as `SetOverlayGlow` | Nothing: its `DrawContent` goes |
| `HotbarSlotElement` | Empty fill, border, white inner fade; armed, selected, menu and drag glows | Icon with its cooldown; the key, costs, quantity and countdown as labels (Decision 7) |
| `SpriteSheetView`, `SpritePlacementPreview` | Background, as the content colour | The sheet, the preview |

- `GridSquareRenderer` goes: its base becomes the cells' `ContentBackgroundColor`, and its states become the shared helper.
- `HotbarContent` keeps deciding each slot's state, and the slot element asks it, as it does now for drawing.

### 5. What stays content, against the TODO item

- **`ToggleActiveMarker`** marks the icon, not the cell: on an action card it covers only the icon's square, and the numbers are drawn
  over it.
- **`ListView`'s column bar and row colours**, and **`Dropdown`'s rows**. Lists draw their own rows so that thousands stay cheap
  (IMPLEMENTATION-NOTES "Control content").
- **`Tooltip`'s row glows**: a row isn't an element.
- `Toggle`'s checkbox with its hover, `ColorField`'s swatch, `SplitPane`'s splitter and the field arrows, as the TODO item says.

### 6. A click on a border is a click on the element

- Without this, giving hotbar slots a real border would leave a 2 px edge that ignores clicks.
- `HandleClick`, `HandlePress` and `HandleDoubleClick` accept a point on the border, moved to the nearest point inside, so a list never
  sees a position outside its rows.
- A window's resize edge is found before any of these, so resizing is unaffected.
- Buttons and cells gain their outermost pixel.

### 7. A cell's text is above every glow

- **Hotbar:** the key, costs, quantity or charges, and countdown move to `DrawLabels`, above the white inner fade and the armed,
  selected, menu and drag glows.
- Today the costs and quantity are under all of these, and the key is under the menu and drag glows. All of them become easier to read.
- **Grid cells already do this** and keep doing it: their highlights are under the content, and the toggle marker is drawn before the
  numbers and the key.
- A disabled slot's text is still dimmed with the rest of the slot, except the potion countdown, which is always drawn in full, as now.

## Phases

Each ends with the tests passing and a stop for your check. `PLAN-grid-multi-select.md`, which edited the same cells and hotbar, is
complete, so Phase 1 can start.

### Phase 1: Element and the engine's controls

- `ElementHighlight`, its list, the two hooks, `DrawLabels`, `FocusBorderRectangle`, `HeaderBackgroundColor`, `BorderOpacity`,
  `InteriorAndExteriorFade`.
- The six controls, `PressableElement`, `Window`, `Folder` and the two Workshop views. `Draw` is no longer virtual.

Check in game and in the Workshop:
- Tab through an inspector's fields: each shows the gold border, and a toggle shows it around its checkbox only.
- Hover buttons, title buttons, tabs and the filter button: they darken as before.
- Window title bars and the notification folder look as before, open and minimized.
- In the Sprites tab, change the sheet's shade, then select a sheet in the Sheets tab: it has the standard background.

### Phase 2: the grids

- The cells drew their glows inside their border already, so inward fades stay where they were; only outward ones move, out by the border's
  one pixel. A hotbar slot's inward glows start at its outer edge today, so check them in Phase 3.
- The four cells, the shared helper, `CurrencyElement`, the ability score window and `EmptyTradeSlotCell`. `GridSquareRenderer` goes. The shared helper is `GridCellHighlights`.

Check in game:
- Inventory and Actions windows, as icons and as cards: hover, select, and open a menu on a cell.
- Compare mode: cells that can be compared glow green, and the others are grey.
- A lit torch still shows its marker, with its count readable over it.
- A shop with the trade window open: empty slots glow, and prices are readable.
- Gold and Credits rows, and the Ability Scores window, on hover.

### Phase 3: the hotbar

- The slot's border, fill and glows, its text as labels (Decision 7), and clicks on borders (Decision 6).
- Text keeps its place, measured from the slot's outer edge. Inward glows start two pixels further in, inside the border.
- The marker of a toggle that is on is now under the text, as in the grids.

Check in game:
- Empty, usable, disabled, locked and cooling-down slots, and a slot holding a lit toggle.
- Arm a slot, select its item in the inventory, open its menu, and drag an item over the bar.
- Click the very edge of a slot, a button and an inventory cell: each responds.
- Resize a window from every edge and corner.
- The key, costs, quantity, wand charges and potion countdown are untinted while the slot is armed, selected, has its menu open, or an
  item is dragged over the bar.

### Phase 4: measure and document (run after Phase 5)

- An A/B benchmark of the windowed draw against the build before Phase 1, with the inventory open.
- IMPLEMENTATION-NOTES (a new entry, "Element draw steps") and the UIEngine part of CLAUDE.md.
- TODO.md: this item goes. "Element behaviors as composed features" is updated: the order is settled, and stacked glows are highlights,
  so its glow feature needs to hold only the two glows.

### Phase 5: consistent slot text, wider inventory

Asked for 2026-12-25. Phase 4 measures and documents the finished result, so it runs after this one.

**Slot text**
- **A hotbar slot shows an item's count as the inventory does**: a plain number, bottom left, in the inventory's size and shadow. Today it
  is a smaller "x5", centred and cut off by the slot's bottom edge.
- One drawing helper and one font size, in pixels, serve both, so the two can't drift apart. Wand charges ("5/6") take the same place and
  size.
- The count lines up with the key at the left, and sits above the bottom edge by the depth of an inward glow, clear of it.
- An item that also has a cost would have two numbers in that corner, so an item's cost moves to the bottom right. An action's cost stays
  where it is.
- **The key on an inventory cell matches the one on a slot**: same size, place and outline. Today it is about 10 px against 14 px. The
  Actions window's cells use the same label, so they change too.

**Sizes**
- A card goes from 144 to 216 px wide (`ShopCellWidthMultiplier` 4 to 6), and the inventory window from 613 to 920 px. A row still holds 4
  cards, and 24 icons instead of 15.
- The Actions window shares both sizes, so it grows with them.
- **Shop cards are the same cards**, so the shop window grows by the same 144 px it needs for its two columns.
- **What only borrows the inventory's width keeps its own**: a Comparison column (two at 920 px wouldn't fit the 1600 px screen) and the
  Ability Scores window (4/3 of the inventory's width) get constants holding today's values.
- **While comparing beside a shop at 1600 px**, the inventory is narrowed by the 40 px or so the row is short, so all three windows still
  fit in it (`ComparisonLayout`).
- **The inventory opens further left**: at today's x of 300, it and the shop would need 1,687 px. The shop, loot and trade windows' places
  beside it are checked at 1600 x 900.

Check in game:
- The same stack in the inventory and on the hotbar: the count and the key look the same in both.
- A wand's charges, and counts of 1, 2 and 3 digits.
- Card view: most item and action names fit, and a long one is still cut with "...".
- Inventory alone, with a shop, with a shop and the trade window, and with a corpse: nothing opens off screen or over another window.
- Compare mode and the Ability Scores window are the size they were.

## Tests

- **Highlights for each state**, with no graphics device: each cell hovered, selected, menu open, comparable, and several at once, in
  order; a slot armed, selected, disabled and accepting a drag.
- **Focus border**: which controls give one, where, and none for a hidden element.
- **Clicks on borders**: a button, a cell, a slot, a list's last row, and a resizable window, whose edge still resizes.
- **Pooling**: a sheet view reused after a shade change has the standard background.
- **Labels**: a hotbar slot has them, and a plain element doesn't.
- **Slot text** (Phase 5): a slot's count and key use the inventory's font size.
- **Architecture**: only `Element`'s glows, the highlight drawing, tooltip rows and `ToggleActiveMarker` call `GlowRenderer.Draw`, so a
  new cell can't draw its own.

Draw order inside `Element.Draw` isn't covered: tests have no graphics device, and the batch can't be replaced by a recording one. The
in-game checks cover it.

## Risks

- **Every element pays three more virtual calls per draw** (two for highlights, one for `HasLabels`). Phase 4 measured it: nothing past
  the spread between runs, so the flag set at `Build` that would skip them wasn't needed.
- **A slot's content area shrinks by its border.** The icon already uses the smaller area, but the numbers and the key are placed from
  the outer edge, so their offsets change with it.
- **Decision 6 reaches every element with a border.** It has its own tests, and it can be limited to hotbar slots if something
  misbehaves.

## Not in this plan

- Splitting `Element` into features: its own TODO item, which this makes simpler.
- New looks, colours or animations. The only intended visual changes are Decisions 3 and 7 and the two bugs fixed.

## Answers (2026-12-25)

1. **A click on any border counts as a click on the element** (Decision 6).
2. **The key, costs, quantity and other text on a slot sit above the glows**, for readability (Decision 7). The first draft put them
   under.
3. **List, dropdown and tooltip rows stay as content** (Decision 5).
