# Items drawn with a picture of their own on the map (2026-12-28)

An item's icon is flat and bold and the map is painted, so an icon lying on the ground looked out of place. An item can now name a second
sprite for the ground.

- **The rule:** icons are interface. An item lying on the ground draws its map sprite (`ItemDefinition.MapSpriteId`, `msp`), or its icon when it has
  none. Grids, the hotbar, Item Details, the drag ghost and the map's floating badges always draw the icon.
- **One place decides:** `MapViewQuery.TryGetVisual`, for a pile holding one item. The renderer, the pointer picker and the entity portrait
  (the inspector, the loot window) all start from it, so a pile's portrait is what lies on the map, as a chest's is.
- **Each item names its own.** Nothing is worked out from its kind: such a rule would be a second place that decides, and couldn't tell a
  health potion from a mana one. Items may share a map sprite, and the Workshop doesn't warn about it as it does for a shared icon.
- **The pictures are the packs'**, chosen to differ in shape as well as colour where two items are opposites (Cure Poison and Toxic Flask).
  Hovering and the Left Alt labels tell two alike apart. The Sun Tomb pack's icons were passed over: they are flat, close to our own.
- **Tomes** are made in code, so their map sprite is a constant, `BuiltInSpriteIds.TomeOnTheGround`. A lone tome used to be called "Item Pile",
  because no catalog holds a tome: `ItemPileContents.TryGetOnlyItem` now falls back to the first stack's `Override`, the catalog still first.
- **A missing map sprite fails as a missing icon does**, at its file, line and column, called a "map sprite" (`SpriteReferenceValidation`,
  `GameContent.SpriteReferenceFailures`, `ContentSpriteIds`).

## What other games do

- Diablo II, Fallout 2, Baldur's Gate and Stoneshard keep an inventory icon and a ground picture apart. The ground one may be shared
  (Diablo II) or a plain bag (Baldur's Gate).
- One picture everywhere (Shattered Pixel Dungeon) only looks right when icons and map share a style.
- Diablo IV first painted its icons to match its world, and found they didn't come across well at small sizes.

## Rejected

- **Redrawing the icons to match the map**: they are made to read at small sizes.
- **A shader or palette pass that brings the styles closer**: it can't take an outline away or add painted form.
- **A dropped icon framed as a token**: loot would read as interface lying on the floor.
