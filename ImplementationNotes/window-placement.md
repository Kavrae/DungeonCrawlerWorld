# Window placement (2027-01-01)

A window the player moved or resized opens there again, in this game and the next, for that character. One they never touched opens
at its default.

- **`PlacedWindows`** (UIEngine, over the character's `ui.json`) is the one place that applies and saves placements. A controller asks
  it where to open, giving its setting and defaults, then has it follow the window until it closes.
- **A `WindowPlacement` is an optional position and an optional size.** What the player never changed keeps following the default, so an
  Inventory only ever moved still gets a later change to its default size:

  ```json
  {
    "WindowPlacement.Health": "300,150",
    "WindowPlacement.Inventory": "40,90 1100x600",
    "WindowPlacement.InventoryInTrade": "968x455"
  }
  ```

- **Only the player's own drag is saved, as they let go** (`Element.PlacedByUser`). A trade, a comparison and the options menu all move
  windows, so saving on `Moved`, or as a window closes, would save those. A click, or a drag back to the start, saves nothing.
- **A saved place wins over opening beside another window**, even if the two then overlap. Each window decides alone.
- **A trade has places of its own**: Trade, Shop and Inventory-in-a-trade, so arranging a trade never moves the usual Inventory. Those not
  moved keep their place in the row (`TradeWindowRow`).
  - Inventory is narrowed for the row before its trade size is applied, because that lowers its minimum width. The other way round,
    a narrow width saved in a trade would be pushed back up to the usual minimum.
  - An Inventory widened in a trade but not moved still opens in the row, so the row is planned with that width, and the window opens no
    wider than the row has room for. A resize of the height alone saves the width too.
  - Every way a trade ends closes Inventory, so nothing has to switch its setting back.
- **Every loot window shares one place**, whichever corpse or container it shows.
- **Loot, Shop, Trade and Loot Boxes save their position only** (`FollowPosition`): what they show decides their size.
- **The options menu still places what is opened from it**, or the window could cover the menu. One left too wide to fit beside the menu is
  narrowed while it is there, and Reset Placement puts it back beside the menu (`PlacedWindows.WasReset`).
- **Fitting to the screen happens as a window opens and is never saved**, so a small screen doesn't destroy places chosen on a large
  one. A window with no minimum size of its own opens at least 160 x 80, so one shrunk to almost nothing can be found again.

**Reset Placement**, in the window's right-click menu, forgets the saved place and puts the window where its default says now.

- The default is asked for again rather than remembered: a loot window goes beside Inventory wherever that has been dragged since.
- It is grey when nothing is saved, and while a comparison places the window: ending the comparison would undo the reset.
- In a trade it resets that window's trade place alone.

**Not saved**

- Which windows were open: most of them pause the game, so it would start paused.
- Settings, which the options menu always places, and notifications, dialogs and the New Quest popup.
- Whether the inspection window is minimized: it starts with nothing to show.
- The HUD, which belongs to "UI edit mode" (`TODO.md`).

**Accepted:** the Ability Scores window widens itself when Admin Mode adds two columns. That isn't a drag, so it isn't saved, but a
resize made in Admin Mode is, and then opens that wide outside it too. Reset Placement undoes it.

Tests: `PlacedWindowsTests`, `WindowPlacementTests`, `ItemWindowCoordinatorTests`, `LootboxResultsWindowControllerTests`,
`OptionsMenuControllerTests`.
