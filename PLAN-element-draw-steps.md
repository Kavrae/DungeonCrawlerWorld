# Plan: Every element draws its chrome through Element's own steps

**Status:** written 2026-12-25, awaiting your answers to the three questions at the end. From TODO.md "Separate the drawing of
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

### 1. The order stays, with two places added

| Step | Drawn | Said by |
|---|---|---|
| 1 | Border | the border options, `BorderOpacity` (new) |
| 2 | Glow around the element | `SetGlow` |
| 3 | Header fill, then the header | `HeaderBackgroundColor` (new), `DrawHeader` |
| 4 | Background | `ContentBackgroundColor` |
| 5 | **Highlights under the content** (new) | `AddHighlightsUnderContent` |
| 6 | Content, then children | `DrawContent` |
| 7 | Overlay fill, overlay glow, **highlights over the content** (new) | `OverlayFillColor`, `SetOverlayGlow`, `AddHighlightsOverContent` |
| 8 | Scrollbars, tooltip indicator | as now |
| 9 | **Focus border** (moved here) | `FocusBorderRectangle` (new) |

- Scrollbars stay above the overlays, not below as the TODO item has it: a wash over a scrollbar would make it harder to read and grab.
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
| `HotbarSlotElement` | Empty fill, border, white inner fade; armed, selected, menu and drag glows | Icon with its cooldown, numbers, key |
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

### 6. A click on a border is a click on the element (question 1)

- Without this, giving hotbar slots a real border would leave a 2 px edge that ignores clicks.
- `HandleClick`, `HandlePress` and `HandleDoubleClick` accept a point on the border, moved to the nearest point inside, so a list never
  sees a position outside its rows.
- A window's resize edge is found before any of these, so resizing is unaffected.
- Buttons and cells gain their outermost pixel.

### 7. The hotbar's key labels go under the glows (question 2)

- Today the key is drawn over the white inner fade and the armed glow, but under the menu and drag glows. The cost and quantity at the
  bottom of the slot are already under the white fade.
- With every glow in one step, the key looks as the cost and quantity do now: slightly lighter at the slot's edge, tinted gold when
  armed.

## Phases

Each ends with the tests passing and a stop for your check. **Start after `PLAN-grid-multi-select.md` is finished**: Phases 2 and 3
here edit the cells and the hotbar that it is changing now.

### Phase 1: Element and the engine's controls

- `ElementHighlight`, its list, the two hooks, `FocusBorderRectangle`, `HeaderBackgroundColor`, `BorderOpacity`,
  `InteriorAndExteriorFade`.
- The six controls, `PressableElement`, `Window`, `Folder` and the two Workshop views. `Draw` is no longer virtual.

Check in game and in the Workshop:
- Tab through an inspector's fields: each shows the gold border, and a toggle shows it around its checkbox only.
- Hover buttons, title buttons, tabs and the filter button: they darken as before.
- Window title bars and the notification folder look as before, open and minimized.
- In the Sprites tab, change the sheet's shade, then select a sheet in the Sheets tab: it has the standard background.

### Phase 2: the grids

- The four cells, the shared helper, `CurrencyElement`, the ability score window and `EmptyTradeSlotCell`. `GridSquareRenderer` goes.

Check in game:
- Inventory and Actions windows, as icons and as cards: hover, select, and open a menu on a cell.
- Compare mode: cells that can be compared glow green, and the others are grey.
- A lit torch still shows its marker, with its count readable over it.
- A shop with the trade window open: empty slots glow, and prices are readable.
- Gold and Credits rows, and the Ability Scores window, on hover.

### Phase 3: the hotbar

- The slot's border, fill and glows, and clicks on borders (Decision 6).

Check in game:
- Empty, usable, disabled, locked and cooling-down slots, and a slot holding a lit toggle.
- Arm a slot, select its item in the inventory, open its menu, and drag an item over the bar.
- Click the very edge of a slot, a button and an inventory cell: each responds.
- Resize a window from every edge and corner.
- The keys are readable on every slot (Decision 7).

### Phase 4: measure and document

- An A/B benchmark of the windowed draw against the build before Phase 1, with the inventory open.
- IMPLEMENTATION-NOTES (a new entry, "Element draw steps") and the UIEngine part of CLAUDE.md.
- TODO.md: this item goes. "Element behaviors as composed features" is updated: the order is settled, and stacked glows are highlights,
  so its glow feature needs to hold only the two glows.

## Tests

- **Highlights for each state**, with no graphics device: each cell hovered, selected, menu open, comparable, and several at once, in
  order; a slot armed, selected, disabled and accepting a drag.
- **Focus border**: which controls give one, where, and none for a hidden element.
- **Clicks on borders**: a button, a cell, a slot, a list's last row, and a resizable window, whose edge still resizes.
- **Pooling**: a sheet view reused after a shade change has the standard background.
- **Architecture**: only `Element`'s glows, the highlight drawing, tooltip rows and `ToggleActiveMarker` call `GlowRenderer.Draw`, so a
  new cell can't draw its own.

Draw order inside `Element.Draw` isn't covered: tests have no graphics device, and the batch can't be replaced by a recording one. The
in-game checks cover it.

## Risks

- **Every element pays two more virtual calls per draw.** Phase 4 measures it. If it shows, a flag set at `Build` skips them.
- **A slot's content area shrinks by its border.** The icon already uses the smaller area, but the numbers and the key are placed from
  the outer edge, so their offsets change with it.
- **Decision 6 reaches every element with a border.** It has its own tests, and it can be limited to hotbar slots if something
  misbehaves.

## Not in this plan

- Splitting `Element` into features: its own TODO item, which this makes simpler.
- New looks, colours or animations. The only intended visual changes are Decisions 3 and 7 and the two bugs fixed.

## Questions

1. **May a click on any border count as a click on the element (Decision 6)?** I recommend yes. The alternative is hotbar slots only,
   which leaves the dead pixel on buttons and cells.
2. **May the hotbar's key labels go under the glows (Decision 7)?** I recommend yes. The alternative is to keep the hotbar's glows in its
   own drawing, which leaves the hotbar as the one exception.
3. **Do list rows, dropdown rows and tooltip rows stay as content (Decision 5)?** I recommend yes. Moving them would mean an element for
   each row.
