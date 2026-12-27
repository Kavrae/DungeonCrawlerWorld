# Inspection V2 / Player selection menu

`InspectionWindow`/`InspectionWindowContent` replaced debug-only `SelectionWindowContent`. Basic mode
(click tile): curated view. Detail mode (right-click -> Inspect): single-target follow, shared
cooldown, always appends the old raw `ComponentInspector` dump as an Admin section. Skill-gated content
depth still open (blocked on Skills).

Basic mode ends with one block per aura reaching the tile (2026-11-07), strongest first: "Aura: name", its
strength there, "From:" the aura's credit (`AuraView.CopyAurasAt`, the same `AuraField.PowerReaching` credit
kill credit uses, with no entity left out; omitted when the credit is the aura itself), then the definition's
`Description` (content key `d`, written for the player). The list is re-read only when the tile or
`AuraView.Version` changes, and the window rebuilds only when it differs.

**Subject block layout and characteristic icons (2026-11-20).** An entity's and a tile's portrait are 80 px. Beside
an entity's portrait, the right column stacks:
- name, race, class and "Unsimulated";
- the characteristic icon row, with 6 px above it so a full icon never touches the text;
- the health bar, as wide as the column.

The header is as tall as the portrait or the column, whichever is taller, and an aura block, which has no portrait, is
as tall as its rows.

A **characteristic icon** is a small icon with its own tooltip, one per thing worth telling about the entity at a
glance:
- `CharacteristicIcon` is a value: tooltip text, then a sprite name and glyph or a footprint.
- `CharacteristicIcons.For(OccupantView)` lists an entity's icons in order. A new icon is an entry there, not a new
  element, and the inspector builds each with `IconElement` or `FootprintIconElement`.
- Icons are never compared side by side, so each must read alone.

The first icon is **Size**:
- The category is Game's one rule, `EntitySizeCategories.Of(footprint, kind)` (`Game.Blueprints`): Tiny when the
  entity is Tiny, else the footprint's largest dimension (1 Normal, 2 Large, 3 Huge; a 1x2 is Large).
- Tiny draws `PresentationSpriteIds.TinySize`, or `⁘` without the art. Any other size draws the entity's own footprint, one
  square per tile (`FootprintIconElement`), on the scale of the largest footprint
  (`ResolvedBlueprint.MaximumFootprintTiles`). A 1x1 is visibly smaller than a 2x2, and a larger maximum later only
  makes the squares smaller.
- The tooltip is `Size : <category>` then `Footprint : <columns>x<rows>`.
- It is read from `IMapViewQuery.TryGetOccupant`, which a skeleton answers, so an unsimulated creature shows its size
  without being built.
