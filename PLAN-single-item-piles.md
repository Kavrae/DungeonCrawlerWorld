# Plan: An item pile holding one item looks like that item

**Status:** confirmed 2026-12-25 with all three recommendations (see Questions). Phase 1 built and checked 2026-12-25; Phase 2 built and checked 2026-12-25; Phase 3 built and checked 2026-12-25. Complete. From TODO.md "An item pile holding one item looks like that item", with one addition: what
lies on a tile is drawn much smaller than a creature, but still recognizable.

## Goal

A dropped Health Potion looks like a small potion on the ground and is called "Health Potion" everywhere. A pile of several
things is a small bag called "Item Pile".

## Today

- **Every pile is drawn as the Stone Crypt sacks, as big as the player.** At the default 64-pixel tile:

| Drawn | Width | Height |
|---|---|---|
| Player (whole image) | 32 | 60 |
| Item pile (painted part) | 59 | 56 |
| A potion icon, if drawn by today's rule for sprites with no placement (painted part) | 33 | 56 |

- So swapping in the item's sprite isn't enough. Item icons are 128x128 pictures with no placement, which the map draws one tile wide.
- **A pile also carries the loot bag badge**, in its tile's top-right corner. It never goes grey, because a pile is never marked looted.
- **Looks come from one place, names from two.** `MapViewQuery.TryGetVisual` answers for the map, the inspector and the loot
  window's icon. `EntityNaming` answers for names, but has a second, static copy of its rule for damage credit
  (`ActionSource.FromEntity`).
- **Clicking doesn't depend on the picture's size.** A click anywhere on a pile's tile already opens it.
- **The Left Alt labels already name the contents** ("Health Potion x3"), so they need no change.

## Decisions

### 1. What counts as one item

- Every stack has the same `ItemDefinitionId`, and the pile holds no Gold or Credits.
- Differences between units don't matter: a lit and an unlit idol, or two wands with different charges, are still one item.
- Read from the contents each time, never stored, so it can't fall out of step. The check stops at the first different stack.
- One function answers it: `ItemPileContents.TryGetOnlyItem` (Game, ItemPiles).

### 2. The blueprint asks for it

- `AppearanceFacet` gains `ShowsOnlyItemHeld`, set only by `ItemPile`. `TryGetVisual` and `EntityNaming` read the contents only
  for a blueprint that sets it, as they read the looted pool only for one with an opened sprite. Creatures pay nothing.
- An entity's own `SpriteComponent`, `GlyphComponent` or `DisplayTextComponent` still wins.
- Chests and corpses keep their own look whatever they hold.

### 3. Size on the ground

| Lying there | Size | At 64 pixels a tile | Against the player's 60 |
|---|---|---|---|
| One item | a box 0.4 of a tile wide | 26 px; a potion paints about 13 x 23 | about 40% as tall |
| A pile of several | 0.55 of a tile wide | about 33 x 31 | about half as tall |

- **One item: a drawing rule, not data on each sprite.** `EntityVisualView` says it is an item on the ground, and
  `MapEntityLayout` fits its sprite into the box, keeping its shape. Every item is covered, a mod's included, and
  inventory icons don't change.
- The box is one constant, `GroundItemTiles`, to tune by eye in Phase 2.
- **The bag: its sprite's own `PixelsPerTile`**, 128 to about 232, which can be tuned in the Workshop. Nothing else draws that sprite.
- The item shows the same cell as its inventory icon, never a variant picked by the pile's seed.
- An item with no usable sprite draws its glyph in the small map font.

### 4. Where it lies

- In the tile's front corner, not its centre. Drops often land on the player's own tile, where a small item at the centre would be
  completely hidden behind the player. At the front, a little over half of a potion shows below their feet.
- It lies in the front corner of its tile's ground, on a box the item's own size (`MapEntityLayout.ItemGroundOf`), so it works in both views and
  takes its tile's light.
- The bag stays centred, where it shows on both sides of a creature.

### 5. No loot bag badge on piles

The badge would be almost as big as the item, and the item already says there is something to take. It goes from every pile, and
stays on chests and corpses.

### 6. Names and descriptions

- The item's plain name, with no count: the right-click header, Inspection, the loot window, the activity log and credit.
- Inspection shows the item's description. That is markup, so `DescriptionOf` returns `FormattedText`: parsed for an item, taken
  literally for a blueprint.
- **Open views follow the contents.** Inspection rebuilds when the pile's only item changes, and the loot window's name line
  updates as things are taken or added.
- The loot window shows "Slain by" and "Died at tick" only for something that died. Today a potion on the floor would read
  "Slain by: Unknown".
- The cursor and the menu option still say "Open", as you decided in the cursor text plan.

### 7. Counts and lit items

- **No count on the map.** At this size the number would be as big as the item. Left Alt shows it, and so does the loot window.
- **No lit marker on the map.** Every toggle item today has an aura or light that already shows on the ground. The marker is
  a square glow made for cells, and it stays in the loot window.

### 8. Credit

- A lit Toxic Idol lying alone is credited as "Toxic Idol", in kills and in Inspection's "From:" line.
- Credit is fixed when the aura is placed, as for every source: adding a second item later leaves it "Toxic Idol", and an idol
  dropped into an existing mixed pile is "Item Pile".
- `ActionSource.FromEntity` takes the build's `EntityNaming` in place of the blueprint registry, and the static copy
  of the naming rule goes.

## Phases

### Phase 1: names and looks

- `ItemPileContents`, `ShowsOnlyItemHeld`, `TryGetVisual`, and `EntityNaming` with the item catalog. Its callers follow:
  `GameViews`, `MapViewQuery`, `PlayerActivityLog`, `GameComponentPropertyMeanings` and `InspectionWindowContent`.
- Inspection and the loot window (Decision 6).
- The loot bag badge goes from piles (Decision 5).
- Items are still a full tile wide until Phase 2.

Check in game:
- Drop a Health Potion: the map, right-click header, Inspection and loot window all show it.
- Drop a scroll on it: it becomes "Item Pile". Take the scroll back with the window open: map and window both return to the potion.
- Drop Gold on a lone potion: "Item Pile".
- Drop two wands with different charges: one wand.
- Piles have no loot bag badge. Chests and corpses keep theirs.

### Phase 2: size and place

- `MapEntityLayout` places the item, for the renderer and the pointer picker alike. The sacks' `PixelsPerTile`.

Check in game:
- Drop a potion, a scroll, a wand and a mixed pile side by side near a goblin: each is clearly smaller than the goblin, and you
  can tell which is which.
- Drop one under yourself: you can see it at your feet.
- Look at them in dim light and beside a torch, and at a smaller tile scale (`--map-tile-scale`).
- Click the item, then the empty part of its tile: both open it.

### Phase 3: credit and documents

- Decision 8: 6 calls in the game and about 35 in tests.
- IMPLEMENTATION-NOTES ("Item piles and dropping"), CLAUDE.md, and delete the TODO item.

Check in game:
- Put a lit Toxic Idol on the ground and let it kill something: the Toxic Idol gets the credit. Inspect a tile in its aura:
  "From: Toxic Idol".

## Tests

- **One item or not:** one stack; several of one item; different overrides; two items; an item with Gold; with Credits; empty.
- Look and name change as contents do, and an entity's own override still wins. A chest holding one item is still a chest.
- A pile put back after its neighborhood unloads still looks like its item.
- Drawn size and place in both projections: inside the tile's front, smaller than a 1x1 creature, wide and tall art both keep
  their shape. The picker finds exactly what is drawn.
- With no spritesheets, the item's glyph is drawn.
- Inspection and an open loot window follow a change. A description with markup shows no tags.
- Credit names the idol.

## Risks

- **Many items share one picture.** The Toxic Idol, Dread Idol and most draughts all use "Default Potion", so on the ground they
  look the same. Telling them apart needs their own sprites, set in the Workshop's Items tab. This plan doesn't choose them.
- **Small dark items on a dark floor** may be hard to see. If Phase 2's check shows it, raise the box size first. A faint outline
  is the fallback.
- Performance: one short walk over a visible pile's stacks each frame. Piles are few, so I don't plan a benchmark.

## Not in this plan

- A pile holding only Gold or Credits drawn as coins.
- Rarity on the ground ("Rarity dots on item labels", TODO), and throwing by drag (TODO).
- Using an item where it lies (TODO).

## Questions

All three answered yes, 2026-12-25.

1. **Should the mixed pile's bag shrink too** (Decision 3)? I recommend yes: at its present size it is as tall as the player.
2. **Does the loot bag badge go from piles** (Decision 5)? I recommend yes.
3. **Is it right to show no count on the map** (Decision 7)? I recommend yes. Otherwise a stack of 5 would carry a small "5".
