# Plan: Damage type icons before their keyword

**Status:** confirmed 2026-12-25, all four recommendations accepted. Phase 1 built and checked 2026-12-25; Phase 2 built and checked 2026-12-25;
Phase 3 built and checked 2026-12-25; Phase 4 written 2026-12-25. **Complete.** See IMPLEMENTATION-NOTES "Icons in text" and
"Held effect icons and tooltips".

## Goal

Wherever a damage type is named, its icon stands just before the name: a small sprite, or a glyph when there is no sprite. A player
who can't tell the colours apart can still tell the types apart, and Physical, which has no colour, gets a mark of its own.

## Today

**About half of this is already built.** "Player status icons v2" (2026-12-04) gave every type a glyph in `HeldEffectIcons.DamageType`,
with a subtype taking its parent's, and a hit's line already reads "12-16 🔥 fire damage".

| Where a type is named | Icon today |
|---|---|
| A hit's line, and its tooltip's title | Yes |
| An immunity's line, row and title ("🔥 Fire Immunity") | Yes, but its first status effect's |
| Plain Physical ("4 damage") | No, on purpose (`PLAN-advanced-damage-types.md`). Content uses only its subtypes |
| A resistance or damage modifier ("50% 🛡 Fire Resist") | Only the shield |
| What an immunity stops ("Damage: Fire") | No |
| A modifier's sentence ("Takes less fire damage") | No |
| A breakdown's condition ("Holy Ground (Fire)") | No |
| The Tags line and its tooltip | No |
| Authored summaries and descriptions ("A cone of fire"), which the hotbar and sidebar show | No |

- **No type has a sprite.** `HeldEffectIcon.SpriteId` exists and the HUD and floating text would draw it, but it is always null.
- **Text can't hold a sprite.** `FormattedText` has only characters and styles.
- **A type with no glyph shows "?"**, so a mod's type reads "12 ? void damage". The TODO wants no icon there.
- **Item Details' tooltips lose their formatting.** `ItemComparisonStat.TooltipText` is a `string`, so descriptions pass through `.Text`.

## Decisions

### 1. An inline icon is a character with a style

`TextStyle` gains an optional icon, a sprite's Guid. The character it is on stays the glyph used today.

- **`.Text` doesn't change.** Search, sort and copy give what they give today, and existing tests on line text keep passing.
- **The fallback is built in.** With no sprite, or with the art folder missing, the same character is drawn as a glyph.
- **Indices, cutting and the caret keep working**, because the icon is one ordinary character.
- Engine stays free of sprites: it holds a Guid and asks `ITextMeasurer` how wide an icon is.

Rejected: a separate image run that `.Text` leaves out, as the TODO suggests. Every index into the text would need translating, and
the fallback glyph would have to be kept somewhere else.

### 2. Layout rules

- An icon is a square as tall as the line, 14-15 px at the 12 px text size, so no line gets taller.
- **A sprite and its fallback glyph take the same width.** Layout never depends on which art is installed.
- **A line never breaks between an icon and its keyword**: the space after an icon isn't a place to wrap.
- "..." after an icon is drawn as text of its own, never as part of the icon.
- Text typed after an icon doesn't become an icon. Today an insertion copies the style before it.

### 3. Drawing

- A sprite is drawn in its own colours, whole but for its cell's empty margins, in its square. A glyph keeps the keyword's colour.
- In a disabled control the sprite is greyed. In outlined text the sprite has no outline and the glyph does.
- `TextLayoutRenderer` finds sprites through `SpriteSheetService`, which `ElementServices` gains, so every control can show icons.

### 4. One way to write a type's name

`EffectFormatting.AppendDamageTypeName` writes the icon, a space and the name in its colour, as `AppendStatusEffectName` does for status
effects. Every row in the table above goes through it. A type with no icon shows only its name, never "?".

- **Modifiers keep both icons:** "50% 🛡 🔥 Fire Resist". The shield says what changes, the flame which type. `FormatModifier` and
  `TitleOfModifier` build this separately today and will share it.
- **Sentences too:** "Takes less 🔥 fire damage, including status effects (min 1)."
- **Tooltips become `FormattedText`**: `ItemComparisonStat.TooltipText`, the breakdown text and the tag text.

### 5. Authored text gets icons without new markup

Where a summary or description has a damage type's name in that type's colour, such as `[color=Fire]fire[/color]`, the icon is added
before it.

- **Both the word and the colour must match.** `[color=Fire]lava[/color]` gets nothing.
- Status effects work the same way: `[color=Toxic]Poison[/color]` gets ☠, as every other mention of Poison does.
- It is one function in Presentation, replacing `FormattedText.Parse` where the game shows a summary or description. No content file
  changes, and mods get it for free.
- A word with no colour, such as "toxic cloud", stays plain. Descriptions are mostly story, so this is the author's choice.

Rejected: an `[icon=Fire]` tag. It would mean editing every record and declaring icon names, as colour names are declared.

### 6. The sprites

I drew the candidates at 24, 18 and 14 px on a dark background. These stay readable at 14 px:

| Type | Sprite (already in the Sprites table) | Glyph |
|---|---|---|
| Physical, and its subtypes | Emberforge Icon Sword | ⚔ |
| Magic | Arcane Library Icon Star Shard | ✦ |
| Lightning | Stone Crypt UI Sk Lightning | ☇ |
| Energy | Neon Vault Energy Crystals | ✺ |
| Fire | Stone Crypt UI Sk Fire Cast | 🔥 |
| Toxic | Stone Crypt UI Sk Poison | ☠ |
| Blast | Stone Crypt Icon Bomb | 💥 |

- **Two don't match their keyword's colour:** the lightning is blue and the crystals are cyan, while both keywords are yellow.
- Each is a constant in `PresentationSpriteIds`, listed in `UsedByTheInterface`, so the Workshop shows its use and refuses to delete it.
  Changing one later is a one-line edit.

### 7. Status effects and immunities follow

- **Burning and Poison take their damage type's sprite.** They already share its glyph, and would otherwise look different from it.
  Paralysis keeps ⚡.
- **An immunity takes its first damage type's icon**, else its status effect's, as the TODO says and as its colour already works. Only
  Electrical looks different: ☇ instead of ⚡.
- **The HUD and floating text change too**, because they already draw `SpriteId`.

## Phases

Each phase ends with your in-game check.

### Phase 1: every mention has its icon, as a glyph

- `AppendDamageTypeName`, used by every row of the table under "Today", and no "?" for a type without an icon.
- Formatted tooltips (Decision 4) and authored text (Decision 5).
- The immunity order (Decision 7).

**Check:**
- Draught of Insulation (fire and toxic resistance): its summary, both lines and both tooltips show 🔥 and ☠, in simple and advanced mode.
- Drink it: the Health window rows, their tooltips and the HUD tooltip use the same words.
- Fireball on the hotbar: its summary shows 🔥 before "fire" and before "Burning".
- Power Attack shows ⚔ in its line.
- The Comparison window: lines still pair up by type.

**Built, and where it differs from the above:**
- Authored text is `AuthoredText.Parse` / `WithIcons`. A name must be a whole word: "[color=Fire]fireball[/color]" gets no icon.
- The `Magic` tag gets no icon: it says how something is done, not what damage it deals. `Damage.Magic` has ✦.
- Burning's and Poison's own tooltips have the icon too ("Takes 1 🔥 fire damage per stack").
- At 12 px the widest resistance row is about 170 px, in Health window columns of about 240, so none should be cut.
- An icon can still be left at the end of a wrapped line; Phase 2's layout rule fixes that.

**Changed after the first check (2026-12-25):** on the HUD an immunity's icon is inside a shield instead of struck through, and a line with
nothing to say on hover has no tooltip again.

### Phase 2: text can hold a sprite

- Engine: the icon on `TextStyle`, `FormattedTextBuilder.AppendIcon`, the measurer's icon width and the layout rules (Decision 2).
- UIEngine: `SpriteSheetService` in `ElementServices`, and drawing in `TextLayoutRenderer` and the three places that call it directly.
- A row in the Workshop's Control Gallery: an icon in a label, a cut label, wrapped text, a disabled button and a text box.

**Check:** the gallery row, including resizing the window so the text wraps and cuts. The game looks the same as after Phase 1.

**As built:**
- An icon is `TextStyle.Icon`, set by `FormattedTextBuilder.AppendIcon(spriteId, glyph, style)`. Its glyph must be one character.
- `ITextMeasurer.IconWidth` is the font's line height, whatever is drawn.
- A word is hyphenated only by its letters: at least three after its icon stay before the hyphen.
- A line ends with an icon only when it has room for nothing else.
- The gallery's "Icons in text" group takes three sprites from the running game by name, since the engine can't name the game's own, and one
  that doesn't exist.
- **Sprites are shrunk ahead of time**, after the gallery check found them fuzzy beside the text. The graphics card blends two copies, each
  half the size of the last, and neither is 14 px. `SmallSprites` averages the art straight to the pixels it is drawn at, once per sprite
  and size, and cuts off the cell's empty margins so a figure fills its square. No small art needs drawing or registering.
- **Timing** (5,000 formatted cells, Release, old and new builds alternated three times; layout and draw calls only, without the GPU batch):
  9.8-16.6 us to lay a cell out, 11.4-16.0 before; 0.14-0.29 us to draw it, 0.16-0.22 before. That is within the noise between runs. A
  laid-out cell takes about 530 bytes more, once. The whole `ListView` benchmark was not repeated.

### Phase 3: the sprites

- The seven constants, `HeldEffectIcons` naming them, and every glyph written into text becoming an icon.
- Burning and Poison share their type's sprite.
- The HUD's and floating text's icons drawn through `SpriteOrGlyphRenderer.DrawSmall`, so they are as crisp as those in text.
- The HUD's immunity shield holds the type's sprite; the shield itself may become a sprite, if one leaves its middle clear.

**Check:**
- Item Details and Action Details for Fireball, Magic Missile and Volatile Concoction, in both modes, on hover and compared.
- Whether each sprite is clear at 12 px, above all Physical and Energy. Swap any that isn't.
- Stand in lava: the HUD icon, floating text and Health window show the same flame.
- Rename the `Spritesheets` folder and start the game: glyphs everywhere, and every line exactly as wide as before.

**As built:**
- `PresentationSpriteIds` names the seven (`FireDamage`, ...). `HeldEffectIcons` pairs each with its glyph, and a status effect takes the
  sprite of the damage type its ticks deal (`StatusEffectTypeFacts.DamageTypeOf`).
- `EffectFormatting.AppendIcon` is the one place text gets a sprite. An icon with none (Paralysis, modifiers) stays plain text.
- The HUD, an immunity's shield and floating text draw through `SpriteOrGlyphRenderer.DrawSmall`, the HUD's potion included.
- The shield itself is still a glyph.

### Phase 4: documents

- IMPLEMENTATION-NOTES "Formatted text" and "Held effect icons and tooltips", and CLAUDE.md.
- TODO.md: remove this item. "Rich text" > "Inline icons" keeps only what is left: items, currencies, key glyphs and an icon tag.

## Tests

- **Layout:** an icon's width is the same with and without a sprite; no break after an icon; a cut just before, on and just after one;
  a click on either half of it; two icons side by side stay two.
- **Text:** `.Text` is the same with and without icons; `Slice`, `ReplaceText` and `Join` keep icons, and typing after one adds none.
- **Drawing**, on the recording target: sprite or glyph, greyed when disabled, one outline pass.
- **Every built-in type** in every kind of line has its icon directly before its name. An unknown type has none and no "?".
- **Authored text:** word and colour both needed, any capitalisation, and every master summary parsed without losing a character.
- **Existing tests that change on purpose:** modifier lines, `DescribeImmunity`, `AnImmunity_IsItsFirstStatusEffectsIcon`, and
  `AStatusEffect_IsItsGameGlyph`, which expects no sprite.

## Risks

- **Longer lines.** A resistance row gains about 17 px and may be cut in the Health window's narrow columns. Phase 1 checks this first.
- **Draw calls.** Each sprite is its own texture, so an icon in the middle of text splits the batch twice. A details window has perhaps
  ten to twenty. If the frame cost shows, all icons of a layout can be drawn after its text.
- **`TextStyle` grows by a nullable Guid** and is copied often. The 5,000-row formatted `ListView` (0.92-1.22 ms a frame) is measured
  before and after Phase 2.
- **The art is local-only.** A checkout without it shows glyphs, which the equal-width rule keeps tidy.

## Not in this plan

- Icons of their own for Slashing, Piercing and Blunt.
- Sprites for Paralysis and for modifiers (shield, dagger, heart).
- An immunity's shield in text: at 12 px what it holds would be about 5 px, too small to read.
- Links in text, and an icon tag for authors.

## Questions (all answered 2026-12-25: yes to 1-3, start with the seven sprites for 4)

1. **Should plain Physical be marked, "4 ⚔ damage"?** Recommended: yes. The TODO asks for it on every damage line, but it reverses the
   earlier decision that plain Physical stays "4 damage". It would still not be named.
2. **Should authored text get icons automatically** (Decision 5)? Recommended: yes. The alternative is a tag that authors add by hand.
3. **Should Burning and Poison take the sprites too** (Decision 7)? Recommended: yes. It also changes the HUD and floating text.
4. **Are the seven sprites right** (Decision 6), with blue lightning and cyan energy beside yellow keywords? Recommended: start with
   them and judge in Phase 3. Changing the two keyword colours instead would also set Lightning and Energy apart, as they share one yellow.
