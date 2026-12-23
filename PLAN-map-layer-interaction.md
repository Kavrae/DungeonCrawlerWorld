# Plan: MapLayer interaction

**Status:** decisions confirmed 2026-12-23. Not started: wait for the go-ahead. From TODO.md "MapLayer interaction (overview)" and
the items it lists.

## Goal

The player can move between Underground, Ground and Flying. Each layer shows what is on the layer next to it in its own
way, and nothing reaches across layers unless its action says so.

## From your request

- Actions that move the player between layers, for testing.
- Three new shader looks: churned terrain, sound waves, and small blurry creatures.
- Auras affect only their own layer.
- Items dropped while flying fall to Ground and damage whoever is on the tile.
- An action stays on its own layer unless it says otherwise. Magic Missile works between Ground and Flying.
- Page Up and Page Down switch layers while targeting. The map returns to the player's layer after activation.
- Underground and Flying can't detect each other or interact.

## Today

- **Layers are mostly sealed.** Movement, paths, auras, NPC searches and target shapes all stay on one layer. Nothing but
  Admin Mode's teleport could change an entity's layer.
- **Leaks to fix:**
  - `ContainerAccess` ignores the layer, so a corpse or chest directly below can be opened.
  - `TargetResolution.IsAimable` and `RangedAttack` never compare layers. A Fairy overhead can judge the player to be in
    range, though its missile is then traced on its own layer.
  - `MapGameOverlay` draws target tiles by X and Y only, so a telegraph on one layer shows on all of them.
- **Sight:** Flying shares Ground's sight and light. Underground has its own.
- **Local tier** covers only the player's layer. Creatures on the others update less often.
- **Cues:** flyers cast shadows on Ground. Everything else gets a `^` or `v` badge.
- **Flying has no floor or walls**, so a flyer passes over Ground's walls, and the map behind it is empty.
- Page Up and Page Down change the layer shown at any time, for anyone.

## How other games handle it

| Topic | What I found | What this plan takes |
|---|---|---|
| Hitting flyers | Caves of Qud: grounded melee can't hit a flyer, ranged can. A flyer needs Swoop to hit the ground in melee ([Flight](https://wiki.cavesofqud.com/wiki/Flight)) | The same split. Swoop is a good later action |
| Which layers an action reaches | Warcraft III: each ability lists allowed targets, Air and Ground among them ([thread](https://www.hiveworkshop.com/threads/targets-allowed-categorized.370653/)) | A list of layers on the action |
| Underground creatures | StarCraft II: burrowed units can't be targeted without a detector, but area damage still hits them ([Blizzard](https://news.blizzard.com/en-us/article/4546770/game-guide-detection)). Qud: a burrowed creature can't attack until it surfaces ([Burrowing](https://wiki.cavesofqud.com/wiki/Burrowing)) | No reach by default. No area exception, since you asked for none |
| Sensing through the ground | Pathfinder: tremorsense gives a position, not a clear view, only for things moving on the same surface, so flyers are never sensed ([rules](https://2e.aonprd.com/MonsterAbilities.aspx?ID=40)) | Position and size only, and flyers never |
| Aiming at another level | Cataclysm DDA: `<` and `>` change level while aiming, limited by range ([thread](https://discourse.cataclysmdda.org/t/is-it-possible-to-see-shoot-up-down-a-floor-or-more/27370)). Players call it buggy | Page Up and Page Down, limited to layers the action reaches |
| Falling objects | Baldur's Gate 3: damage grows with weight and height, with a minimum of each ([Fall damage](https://bg3.wiki/wiki/Fall_damage)) | Flat now, weight later |
| Showing a lower level | Dwerg Saga's developer blurred lower levels and got visible tile edges ([devlog](https://haikuinteractive.itch.io/dwerg-saga/devlog/118596/january-2020-week-17-de-confuse-shaders-and-mining)) | Blur creatures, never the floor |

These come from search summaries, mostly of wikis and forums. I found nothing useful on how other games *draw* burrowed
creatures or tremorsense, so those two looks follow your description and need judging on screen.

## Decisions

### 1. Who senses whom

| Viewer on | Ground | Underground | Flying |
|---|---|---|---|
| **Ground** | sees | **Churned ground** | Shadow (exists) |
| **Underground** | **Tremorsense** | sees | nothing |
| **Flying** | **Bird's-eye view** | nothing | sees |

- **Names:** "digger detection" becomes *churned ground*, "ground detection above" *tremorsense*, and "ground detection
  below" *bird's-eye view*.
- **One rule, in Game:** `LayerSenses` answers which sense, if any, one layer has of another, and whether the player
  senses an entity. The map, the inspector and the existing shadow rule (`FlyingShadows`) all read it.
- **Sensed is not seen.** A sensed creature can't be selected, targeted, named or attacked. The exception is an armed action that
  reaches its layer, once the map is switched there (Decision 6). Inspecting its tile adds one
  line, such as "Something large is moving under this tile."
- **Always on.** The TODO's detection skills and levels stay there for later.
- **The `^` and `v` badges are removed**, since each case now has its own look.
- Only the player senses for now. NPCs already notice only their own layer.

### 2. The three looks

All three are new modes in the one sprite effect (`SpriteUber.fx`), not separate effect files: the whole UI is drawn in
one pass, and a second effect would break it up.

| Look | Drawn as | Shown for |
|---|---|---|
| Churned ground | The tile's own floor, drawn again with its texture broken up by moving noise, with dark cracks and a soft edge. Neighbouring churned tiles join | Living creatures under a Ground tile the player sees |
| Tremorsense | Rings spreading from the creature, lying flat on the ground, wider for a larger footprint and fainter with distance | Living creatures on Ground within 12 tiles, through walls and darkness |
| Bird's-eye view | The creature's sprite or glyph at about 60% size, blurred | Creatures on Ground tiles the player sees |

- **Speed:** rings and churning repeat about every 2 seconds, well under the three flashes a second limit.
- **They follow sliding steps**, as sprites do.
- **The vertex grows by 8 bytes.** Sprites share sheets, so blurring or shifting one would pull in its neighbours. Each
  quad carries its texture bounds as four 16-bit values. This touches every UI draw, so Phase 3 measures it. The fallback
  is a pre-blurred copy of each sprite.
- **Ground under a flyer:** the Ground floor is drawn dimmed and unblurred, so the player can see where they may land.
  Wall tiles stay black.

### 3. Moving between layers

- **Two actions, Ascend and Descend**, each moving one layer. Two are enough for testing and need two hotbar slots. The
  TODO's Take Off, Land, Burrow and Surface can later reuse the same effect with their own names, costs and races.
- They are ordinary content records with a new effect entry, `LayerChange`. The player starts with both.
- **Immediate, with the normal action lock.** They keep the same X and Y, through `EntityTeleporter`, which already updates
  tiers and auras and ends a walk, an attack and a windup.
- **Refused before anything is spent**, with a message, when there is no such layer or the footprint doesn't fit. A flyer
  can't land on a wall or on another creature.
- The map switches to the player's new layer. An open loot or shop window is treated as if the player walked out of reach.

### 4. Nothing crosses by default

- Containers, corpses, shops and aiming all check the layer.
- **Auras already stay on their layer**, so this adds tests, not code. Light is the exception: Ground and Flying keep
  sharing it, or a flyer would be in the dark.
- **Local tier covers every layer** within its radius. Otherwise a flyer trading shots with the player would act at reduced
  speed. This roughly doubles the Local population, so it is benchmarked on its own.

### 5. Actions that reach other layers

- `TargetingSpec` gets **`CrossLayers`**, a set of layers, empty by default. A caster on one of them can reach any of them.
  Magic Missile gets Ground and Flying.
- A set works both ways. A one-way action such as an earthquake (Underground to Ground only) would need more, and waits
  until one exists.
- **The aimed tile's layer decides everything.** The caster is treated as standing at the same X and Y on that layer, and
  range, path and shape resolve there. Height adds no range.
- **Walls on either layer block the shot**, so flying over a wall doesn't allow shooting through it.
- A shot meets creatures only on the layer it is aimed at.
- Content checks refuse `CrossLayers` on melee, self-only and caster-anchored shapes.
- The default attack stays on its own layer.
- **Fairies' Magic Missile reaches Ground too**, as their version of the spell inherits `CrossLayers`. `RangedAttack` skips
  targets within one tile, which must not count a player directly below. Flyers are meant to be rare but powerful, so any
  imbalance in testing is accepted and not worked around.
- Item and Action Details show "Reaches: Ground, Flying".
- **Scrolls** follow their spell, so a scroll of Magic Missile would reach both layers too.

### 6. Page Up and Page Down

- **With something armed:** they switch among the layers it reaches. If it reaches only one, a message says so.
- **With nothing armed:** they do nothing, except in Admin Mode, where they work as today. Otherwise they would bypass the
  senses above.
- **The map returns to the player's layer** on activation, cancel, disarm, or arming something else.
- A click out of range still walks into range, on the player's own layer.
- A delayed action returns the map when its windup starts. The player's own windup is drawn on whichever layer is shown.
  Other telegraphs show only on the layer they land on.

### 7. Dropping while flying

- The drop is aimed as today, on the player's tile or one beside it, and **lands on Ground at the same X and Y**.
- It joins an item pile already there or starts a new one. It doesn't go into a chest, corpse or shop.
- Over a wall it is refused, with the usual refusal cursor.
- **Damage:** a flat 5 Physical Blunt, once per drop, to every living creature on the tile, credited to the dropper.
  Quantity doesn't matter until items have weight.
- **A drop while flying takes the action lock.** Drops are free and instant today, so dropping a stack one item at a time
  would otherwise be unlimited free damage.
- A toggle item put down while flying, such as a lantern, falls by the same rule and stays lit.
- **A dead flyer falls too**, to the nearest open Ground tile, with no damage. Without this, nobody on Ground could loot
  what they shot down.

## Left out

- Detection skills, stealth, and loudness by movement: they stay in TODO.md.
- NPCs changing layer, falling damage to the faller, Swoop, and earthquakes.

## Phases

Each phase ends with a build, tests and your in-game check.

### Phase 1: seal the layers

- Fix the three leaks. Extend Local to every layer. Add tests that auras never cross.
- Benchmark before and after with `phase-performance-testing`.
- **Check:** ordinary play feels the same, and nothing below or above can be opened.

### Phase 2: Ascend and Descend

- `LayerChange`, its codec, refusals and messages, the two actions, and the map following the player's layer.
- Page Up and Page Down limited to Admin Mode for now. The dimmed ground under a flyer.
- **Check:** go up and down everywhere; try to land on a wall and on a creature; change layer during a walk, an attack and
  with a loot window open; stand on lava, then fly.

### Phase 3: churned ground

- `LayerSenses`, texture bounds in the vertex, the shader mode, the inspector line. Remove the badges.
- Benchmark drawing before and after.
- **Check:** ghosts under the floor, one and several tiles wide; no swimming as the camera moves; nothing on unseen tiles.

### Phase 4: tremorsense

- **Check:** underground, creatures ring through walls out to 12 tiles; chests, piles and flyers don't.

### Phase 5: bird's-eye view

- **Check:** creatures below are small and blurred, with no bits of neighbouring sprites; those in the dark don't show.

### Phase 6: falling items and flyers

- **Check:** drop onto empty floor, a creature, a pile, a chest and a wall; drop a lit lantern; kill a flyer above floor and
  above a wall, then loot it.

### Phase 7: reaching other layers

- `CrossLayers`, its codec, checks, Workshop field and Details line; Magic Missile; Page Up and Page Down while armed.
- Fairies attacking the player on Ground, with their telegraph shown there.
- Tests include a target directly overhead (a path of no length), a Fairy directly above the player, and walls on each layer.
- **Check:** Magic Missile up and down, in both targeting modes, over a wall, out of range and cancelled; Fireball refuses
  to switch layers; Fairies overhead shoot at you, and stop when you go underground.

### Phase 8: measure and document

- A final benchmark against Phase 1's baseline, IMPLEMENTATION-NOTES, CLAUDE.md, and finished TODO entries removed.

## Answered questions

1. **Which pair can't detect or interact?** Underground and Flying. Shadows on Ground stay.
2. **Show the dimmed Ground floor under a flyer?** Yes.
3. **Does a drop while flying take the action lock?** Yes.
4. **Do Fairies' Magic Missiles reach Ground?** Yes, from the start. Flyers should be rare but powerful, and are built properly
   even if testing is unbalanced meanwhile.
