# Plan: Aura look and area colours

**Status:** Decisions 1-9 confirmed 2026-12-24. Complete 2026-12-24: all five phases built and checked in game.
From TODO.md "Aura look: an FFXIV-style indicator for every aura, separate from its light", since removed. As built:
IMPLEMENTATION-NOTES "Aura look".

## Goal

- Every aura that does something reads as an area with an exact edge, lit or not.
- Its look says what to do about it: get out, come in, or ignore it.
- Enemy attack telegraphs use the same colours, so the player learns one set.
- Light becomes only lighting: it reaches past the aura and fades out smoothly.

## Today

| | Now | Problem |
|---|---|---|
| Aura with no light | A glow in its own colour, strongest at the source, cut off square at the last tile | The edge, which matters most, is the faintest part |
| Aura with light (lava) | No glow. Its light is its look | A brighter light nearby washes it out |
| Colour | Each aura's own `GlowColor`. Healing Shrine and Holy Ground declare none, so they glow white | Nothing says whether a colour is good or bad |
| Enemy telegraph | Yellow when it can be dodged, red when it can't (`CombatTargetPalette`) | A second colour language, unrelated to auras |

## Research

### Your references

**The video** (9 s, sampled every 0.1 s). The pink circles have two parts:

- **A boundary that never moves:** a thin bright line with a soft gradient inside it. The middle is almost clear.
- **A ring that repeats once a second:** it starts part of the way out, reaches the boundary in 0.3-0.4 s and has faded by
  about 0.5 s. Then nothing moves until the next one. New rings appear at 2.9, 3.9, 4.9, 5.9 and 6.9 s.

So the area itself doesn't blink. Our auras also tick once a second (`AuraEffects.TickIntervalFrames`), so the same rhythm fits.

**The images:**

- **Attack markers** (cone, lines, ring, square): orange, whatever the attack's element. A bright line, a gradient fading
  inward, and a faint fill. Overlaps show both outlines.
- **Lasting puddles** (the last two sheets): textured in their element (fire, poison, ice, lightning), usually with a brighter
  edge. The theme is in the fill.

**The guide:** the standard marker is transparent orange. Harmful puddles should usually be left. The friendly areas it says to
stand in are mostly blue: Asylum light blue, Collective Unconscious blue-white, Sacred Soil darker blue. It doesn't cover attacks
that can't be dodged.

### Other games

| Game | Colours | Taken from it |
|---|---|---|
| WildStar | Own blue, enemy red, friendly healing green, friendly damage orange, hostile buff purple; colour-blind options | Colour by what it means to you. Five meanings is a lot |
| League of Legends | Ally blue, enemy red. A strong primary element carries the gameplay signal, a fainter secondary one the theme | **Edge for meaning, fill for theme** |
| Guild Wars 2 | Red is hostile, anything else friendly | Players report that friendly areas in many colours are hard to place, and that red on grass is invisible to some |
| Elder Scrolls Online | One colour each for friendly and enemy areas, both chosen by the player | Two meanings are enough. Let the player change them later |
| God of War (2018) | Differently coloured rings for attacks that need different answers | A separate colour for "your usual answer won't work" |
| World of Warcraft | No fixed scheme | Players ask for one outline colour for good and one for bad |
| Xbox guideline 103 | Never colour alone; pair it with shape or pattern | A second sign for every meaning |

How sure this is: League and Xbox were read from a summary page and the guideline itself. WildStar, Guild Wars 2, Elder Scrolls
Online, God of War and World of Warcraft come from search summaries of wikis and forums, because the pages refused to load or
weren't opened. Nothing usable was found for Diablo 4, Lost Ark, Path of Exile or Hades.

### Colour-blind check

Colour difference (CIE76 in Lab; under about 20 is easily confused) with simulated full colour blindness:

| Pair | Normal | Protan | Deutan | Tritan |
|---|---|---|---|---|
| Orange / red | 46 | 30 | **16** | 49 |
| **Orange / magenta** | 86 | 91 | 69 | 30 |
| Orange / green | 103 | **16** | 29 | 105 |
| **Orange / cyan** | 123 | 100 | 114 | 104 |
| **Magenta / cyan** | 104 | 39 | 50 | 132 |
| Red / the player's dark green (today) | 127 | **3** | 36 | 126 |

- Orange with red, and orange with green, both fail for someone.
- Orange, magenta and cyan stay apart for everyone.
- Today an undodgeable enemy attack and the player's own target look the same to a protan player.

## Decisions

### 1. Colour says what to do, not what it is

Your suggested split works, with one addition for auras that can't affect you.

| Meaning | Colour | Second sign | Used by |
|---|---|---|---|
| **Harmful:** get out | Orange `(255, 140, 26)` | Solid edge; rings move outward | Harmful auras; enemy attacks that can be dodged |
| **Harmful, can't be dodged** | Magenta `(230, 30, 130)` | Solid edge; diagonal hatching | Enemy attacks only |
| **Beneficial:** come in | Cyan `(60, 200, 255)` | Dashed edge; rings move inward | Healing Shrine, Holy Ground |
| **Not for you** | Pale grey, faint | Thin edge only, no gradient, no motion | Your own Toxic Aura, Dread |

- **Auras are never "can't be dodged".** You leave one by walking. That meaning belongs to telegraphs.
- **"Not for you" is needed:** Toxic Aura makes its holder immune. Without this, switching it on would put you in a permanent
  danger circle.
- **Alternative:** red for undodgeable, as today. Rejected on the numbers above.
- **Alternative:** green for beneficial. Rejected for the same reason, and because green is already the player's own aim.

### 2. The edge carries the meaning, the fill carries the theme

- Edge and gradient: the meaning's colour.
- Fill: the aura's own `GlowColor`, faint, as strong as the aura is on that tile. Poison stays green inside an orange edge.
- A light aura has no fill of its own, because its light already tints the floor. Lava gets the orange edge over its light.
- An aura with no effects gets no edge. Torch Light, Lantern and Crawler's Light are only light, and the Radiant test auras
  keep only their fill.

### 3. The look

- **Line:** 2 screen pixels at every zoom, on the tile edges the aura really reaches, about 85% opaque.
- **Gradient:** from about 45% at the line to about 10%, over the outer half tile.
- **Not dimmed by light:** the line and gradient keep their colour in the dark and beside a torch. The fill is lit, as now.
- **No line against a wall,** since you can't step out there. This also keeps corridors quiet.
- **Tile edges, not smooth curves.** A circle would show half-tiles as safe that aren't.
- The numbers are starting values, to tune in game.

### 4. Areas with the same meaning share one outline

- Two overlapping harmful auras are one orange area. A lava lake has an edge only at its shore.
- Where harmful and beneficial overlap, both outlines show, with harmful on top and its gradient used.
- This answers the TODO's per-aura question: coverage is needed per meaning, not per aura.
- **Alternative:** an outline per aura, as FFXIV does. Rejected: scattered lava and shrines would fill the floor with lines,
  and the cost would grow with the number of auras.

### 5. One quiet ring a second

- A faint ring crosses the outer 2 tiles in 0.5 s, then rests 0.5 s. The edge and fill never pulse.
- **Harmful moves outward, beneficial inward,** which tells them apart without colour.
- It measures from the edge, not the source, so it works for any shape. Only the shore of a lava lake moves.
- It holds still while the game is paused.
- One ring a second is well under the limit of three flashes a second. The later "Effect Intensity" setting can turn it off,
  and the dashes still tell the two apart.

### 6. Floor only, and only where you can see

- Drawn after the ground image and before churned ground, ground marks, walls and creatures, so all of those cover it.
- **The TODO's separate image for wall faces isn't needed.** `MapWallPlan` caches a face only when it covers nothing but wall
  tiles, and in isometric every wall is drawn live, later. Leaving out wall tiles is enough.
- Only on tiles the player sees now. Today a remembered tile still shows its glow, which gives away an aura that changed out of
  sight.
- Creatures keep their glow as it is. The ground image stops reading the glow.

### 7. Game decides the meaning

- Each effect entry states its own: `IEffectEntry.Bearing` (`Harmful`, `Beneficial` or `Neutral`). It has no default, so a new
  entry can't forget it.
  - Damage, drains and disables are harmful. Heals, mana and immunities are beneficial.
  - A stat modifier or status effect follows its existing polarity.
  - A chained effect follows what it chains.
- An aura with any harmful entry is harmful.
- `AuraView.BearingOnPlayer(auraId)` turns it into "Not for you" when the player's immunities stop every harmful entry, or when
  it changes only NPC drives (Dread).
- Nothing is added to content, so an aura's look can't disagree with what it does.

### 8. Telegraphs take the same colours

- `CombatTargetPalette`'s yellow becomes orange and its red becomes magenta. Both get the edge from Decision 3, and
  undodgeable ones the hatching.
- The rising charge fill stays. It says when the attack lands, and tells a telegraph from an aura: a telegraph fills up and is
  drawn over creatures, an aura doesn't and is drawn under them.
- The player's own aim stays green.
- This goes beyond the TODO item. Leaving it out keeps yellow and red beside orange and cyan.

### 9. Light reaches 3 tiles past its aura

- Formula: `(1 - (d/r)²)² / (1 + 0.05·d²)`, with `d` in straight-line distance and `r` = the source's size + 3. Light becomes
  round instead of a diamond.
- The 3 is a new field on the aura, `LightExtension`, so each aura can have its own.
- **It must not make the player see less,** since a tile is seen at light level 0.1. Level by distance along a row:

| Light | | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| Torch | today | 0.88 | 0.75 | 0.50 | 0.38 | 0.25 | 0 |
| | new | 0.92 | 0.73 | 0.51 | 0.31 | 0.17 | 0.07 |
| Lava | today | 0.75 | 0.50 | 0.25 | 0 | 0 | 0 |
| | new | 0.90 | 0.66 | 0.39 | 0.17 | 0.04 | 0 |
| Crawler's Light | today | 0.50 | 0.38 | 0.25 | 0.13 | 0 | 0 |
| | new | 0.46 | 0.35 | 0.23 | 0.13 | 0.05 | 0.01 |

- No light is seen less far along a row. Lava and the lantern are seen one tile farther, and every light farther on diagonals.
- An extension of 2 was tried: Crawler's Light would drop from 4 seen tiles to 3.
- Content keeps its power numbers (8 is still full). `LightField` counts in 1/32 of a power, which is the TODO's 256.

## Out of scope

- **Showing why an attack hits where it does,** and whether it follows you: TODO "Targeting indicator improvements" and
  "Telegraph whether an incoming attack is aimed at the ground or at you". Hatching is used here for undodgeable, so the second
  one needs a different sign.
- **Player-chosen colours and turning motion off:** they wait for an options menu. All four colours sit in one palette, ready
  for it.
- **Animated fire or poison textures** in the fill.

## Phases

Each ends with a build, the tests and your check in game.

### Phase 1: What an aura means

- **Game:** `EffectBearing`, `IEffectEntry.Bearing` on every entry, and `AuraView.BearingOnPlayer`. It uses the existing immunity
  checks without publishing their events.
- **Tests:**
  - Every built-in aura's meaning, as a table.
  - Mixed effects are harmful, and a chained effect follows its nested ones.
  - Toxic Aura is "Not for you" while its immunity holds and harmful once it ends.
- **Check in game:** nothing to see yet.
- **As built:**
  - `BearingOnPlayer` returns null for an aura with no effects (no edge) and `Neutral` for "Not for you".
  - An entry that can't affect the player counts for nothing, so a mixed aura whose harm they are immune to is beneficial.
  - A cure is beneficial. Layer, size and terrain changes are neutral.
  - An immunity gained or lost doesn't change `AuraView.Version`, so Phase 2's rebuild must also watch the meanings.

### Phase 2: The aura indicator

- **`MapAreaTexels`** (Presentation): one texel per tile over the glow's area.
  - Red, green and blue hold how many tiles deep the tile is inside harmful, beneficial and not-for-you areas: 0 outside,
    capped at 3.
  - Alpha says whether the tile may be drawn on. Walls, unseen and off-map tiles can't, and count as covered, so no edge is
    drawn against them.
  - Rebuilt only when the grid, terrain, sight, auras in view or their meanings change.
- **`SpriteUber.fx`:** a new `AreaIndicator` mode.
  - It reads the tile and its 8 neighbours once and works out all three distances together.
  - Line width comes from screen derivatives, so it is right in both projections.
  - The batch carries the texture, the three colours and the ring's phase, as it does for `SpriteEffectTileOverlay`.
- **`MapRenderer`:** one quad, only over the tiles that need it, and none when nothing does. The ground image and wall faces
  stop reading the glow.
- **`AreaPalette`** (Presentation) holds the four colours.
- **Tests:**
  - Texels for a diamond, two overlapping auras, a wall through an area, unseen tiles, a lava lake, and a light aura with and
    without effects.
  - Draw order in both projections: over the floor, under marks, walls and creatures.
  - No rebuild on an unchanged frame.
- **Check in game,** at the closest and farthest zoom:
  1. Lava beside a torch: a clear orange shoreline, with none between lava tiles.
  2. Healing Shrine and Holy Ground: dashed cyan, rings moving inward.
  3. Poison: orange edge, green inside. Stand on the last tile inside and the first outside, and check that the poison agrees.
  4. Toxic Aura switched on: a thin pale outline that follows you.
  5. Anti-Magic next to a wall: no line along the wall.
  6. Walk away until a shrine is only remembered: its outline goes.
  7. Pause: the rings stop.
  8. Torch and lantern: light only.
- **If it reads badly,** the TODO's second option (a soft bleed plus the thin line) is this shader with the gradient and motion
  turned off.
- **As built:**
  - The gradient's last 10% fades to nothing over the rest of the outer tile, so a large area's middle shows only its fill or light.
  - "Not for you" is a 1 px line at 55%. Beneficial edges have two dashes a tile, which stay on their tiles as the camera moves.
  - The line, gradient and ring strengths are constants together in `SpriteUber.fx` (`AreaLinePixels` to `AreaRingOpacity`); the
    colours are in `AreaPalette`.
  - Where the two overlap, both lines and both rings show, harmful on top, with only the harmful gradient.
  - The fill is the glow at the strength it had. `GlowOpacityMultiplier` on an aura still tunes it.
  - Coverage is read two tiles past the glow's area, so depths are right at the edge of the view.
  - A wall in isometric keeps its light and loses the glow through a new `SpriteGlow.LightOnlyAtGroundPoint`.
  - Churned ground still reads the glow, because it is drawn over the fill.
  - The Workshop's Map tab draws the indicators too, for a player with no immunities.

### Phase 3: Telegraphs

- `MapGameOverlay` draws a second area quad for enemy windups, in orange and hatched magenta, under the existing charge fill.
- `CombatTargetPalette`'s enemy colours move to `AreaPalette`.
- **Tests:** each windup's colour by whether it can be dodged; overlapping windups; a windup half out of sight.
- **Check in game:**
  1. A goblin's dodgeable attack and an undodgeable one, side by side.
  2. A windup landing on Holy Ground, and one on lava. The attack must stand out from the ground under it.
- **As built:**
  - Everyone's attacks of one kind share one outline, as auras of one meaning do.
  - No ring crosses a telegraph. The rising charge fill is its motion.
  - Its floor fill is only the charge fill, so a telegraph never takes an aura's own colour.
  - Hatching replaces the shader's dashed look for that draw (`SpriteEffectArea.IsHatched`): stripes four to a tile across the
    screen, at 40%, 45 degrees in isometric. The constants are `AreaHatchStep` to `AreaHatchOpacity` in `SpriteUber.fx`.
  - Where both kinds overlap, both edges and the hatching show, dodgeable on top.
  - The whole attack is edged, its tiles out of sight included, as its fill already was. There is no edge against a wall the
    player knows of. A wall never explored gives one, so the edge doesn't give it away.
  - The edge measuring is shared with auras (`MapAreaDepths`).

### Phase 4: Light

- **`LightField`:** the new curve, looked up from a table per power and radius, and round reach.
- **Everything that finds light sources must search 3 tiles farther,** or lights will pop in at the edge of the view: terrain,
  field and carried sources, and the three "is it near" checks. The aura's own reach never changes.
- **Content:** `LightExtension` on the aura (`"lx"`, default 3), editable in the Workshop, which shows it only for an aura that
  emits light.
- **Tests:**
  - The table above, and exactly 0 at the radius.
  - Each built-in light is seen at least as far along a row as today.
  - Adding then removing a moving light leaves the sums unchanged.
  - A source just outside the view still lights its edge.
  - The aura's effects reach no farther than before.
- **Check in game:** a torch in a dark room fades to nothing with no visible edge; lava's light passes its orange line; carry a
  lantern past a doorway.
- **As built:**
  - The curve is `LightFalloff`: whole units, 32 to a power, in a table per power and radius by squared distance.
  - A light follows this curve whatever its aura's `Falloff`, which now describes only the aura's effects.
  - `LightExtension` may be 0 to 16. The Workshop shows it once "Emits light" is ticked, through two new inspector questions any
    tab can answer (`IContentInspectorSource.IsFieldShown` and `DecidesShownFields`).
  - Carried lights are looked for a little farther than the extension (a quarter of the largest aura reach more), since a round
    light off the corner of the view reaches farther than its aura's diamond.

### Phase 5: Measure and document

- **GPU:** windowed, against a saved build from before Phase 2, at the farthest zoom with the screen full of lava and with no
  auras. The limit is a steady 60 fps.
- **CPU:** the headless A/B with the phase-performance-testing skill, plus the aura stress run with moving lights, watching
  `SightSystem`. A light reaching 8 tiles instead of 5 covers about 200 tiles instead of 61, so this is where the cost will show.
- If it is too slow, lower `LightExtension` for carried lights first.
- **IMPLEMENTATION-NOTES:** what was taken from FFXIV and what was left out, the four meanings, the colour-blind numbers, and how
  far light reaches.
- **CLAUDE.md:** the meanings, `Bearing`, and that a light aura with effects now has an indicator.
- **TODO.md:** delete this item. Rewrite "Sprite effect: overlap the glow's two texture reads", since the ground no longer
  makes them.

**As built:** the figures are in IMPLEMENTATION-NOTES "Aura look".

- Every run held 60 fps, so `LightExtension` stays 3 for every light.
- **One thing was too slow and is fixed:** laying out the light of a lake of lava took up to 61 ms in a game's first frames, from
  35 before. A light with no wall near it now skips its line-of-sight sweep (`SightBlockerCounts`), which brings it back to 35
  there, and roughly halves the worst frame once warmed up.

## Sources

- [FFXIV AOE guide](https://www.phoenixuprising.net/final-fantasy-xiv-area-of-effect-mechanics-guide/)
- [WildStar: Combat](https://wildstar.fandom.com/wiki/Combat) and [Telegraph](https://wildstar.fandom.com/wiki/Telegraph)
- [League of Legends VFX style guide, summary](https://gdad.wiki/wiki/sources/source-lol-vfx-style-guide)
- Guild Wars 2 forum: [AoE markers](https://en-forum.guildwars2.com/topic/103261-can-someone-explain-the-aoe-differet-markers-to-me/),
  [colour blindness](https://en-forum.guildwars2.com/discussion/18772/colour-blind-insensitivity)
- [Elder Scrolls Online forum](https://forums.elderscrollsonline.com/en/discussion/comment/8101315), one of several threads the search drew on
- God of War: from a search summary that didn't say which page it came from, so treat it as unconfirmed
- [World of Warcraft: frontal visibility](https://www.wowhead.com/news=381733/frontal-visibility-in-dungeons-and-raids-should-be-improved)
- [Xbox Accessibility Guideline 103](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/103)
