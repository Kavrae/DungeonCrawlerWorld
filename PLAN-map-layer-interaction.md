# Plan: MapLayer interaction

**Status:** decisions confirmed 2026-12-23. Phase 1 complete 2026-12-23. Phase 2 complete 2026-12-23. Phase 3 complete 2026-12-23. Phase 4 complete 2026-12-23. Phase 5 complete 2026-12-23. Phase 6 complete 2026-12-23. Phase 7 complete 2026-12-23. Phase 8 complete 2026-12-23. The plan is finished. From TODO.md "MapLayer interaction (overview)" and
the items it lists.

## Goal

The player can move between Underground, Ground and Flying. Each layer shows what is on the layer next to it in its own
way to those who can sense it, and nothing reaches across layers unless its action says so and its user senses the target layer.

## From your request

- Actions that move the player between layers, for testing.
- Three new shader looks: churned terrain, sound waves, and small blurry creatures.
- Auras affect only their own layer.
- Items dropped while flying fall to Ground and damage whoever is on the tile.
- An action stays on its own layer unless it says otherwise. Magic Missile works between Ground and Flying.
- Page Up and Page Down switch layers while targeting. The map returns to the player's layer after activation.
- Underground and Flying can't detect each other or interact.
- Aiming at another layer needs an action that can target it **and** a user who can sense creatures there.
- Two test abilities: one for Ground and Flying, one for Ground and Underground.
- Page Up and Page Down view any sensed layer, armed or not, within the same range in tiles as the current layer.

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
| Underground creatures | StarCraft II: burrowed units can't be targeted without a detector, but area damage still hits them ([Blizzard](https://news.blizzard.com/en-us/article/4546770/game-guide-detection)). Qud: a burrowed creature can't attack until it surfaces ([Burrowing](https://wiki.cavesofqud.com/wiki/Burrowing)) | The same: targeting needs the sense. No area exception, since you asked for none |
| Looking at another level | Dwarf Fortress: keys step the view up or down one level at a time, and another returns it to your dwarves ([guide](https://www.scribd.com/document/35128239/Lesson-1)) | Page Up and Page Down with nothing armed, but only to sensed layers and in range |
| Sensing through the ground | Pathfinder: tremorsense gives a position, not a clear view, only for things moving on the same surface, so flyers are never sensed ([rules](https://2e.aonprd.com/MonsterAbilities.aspx?ID=40)) | Position and size only, and flyers never |
| Aiming at another level | Cataclysm DDA: `<` and `>` change level while aiming, limited by range ([thread](https://discourse.cataclysmdda.org/t/is-it-possible-to-see-shoot-up-down-a-floor-or-more/27370)). Players call it buggy | Page Up and Page Down, limited to layers the player senses; the shot also needs an action that reaches |
| Falling objects | Baldur's Gate 3: damage grows with weight and height, with a minimum of each ([Fall damage](https://bg3.wiki/wiki/Fall_damage)) | Flat now, weight later |
| Showing a lower level | Dwerg Saga's developer blurred lower levels and got visible tile edges ([devlog](https://haikuinteractive.itch.io/dwerg-saga/devlog/118596/january-2020-week-17-de-confuse-shaders-and-mining)) | Blur creatures, never the floor |

These come from search summaries, mostly of wikis and forums. I found nothing useful on how other games *draw* burrowed
creatures or tremorsense, so those two looks follow your description and need judging on screen.

## Decisions

### 1. Who senses whom

What a creature **with the sense** gets from another layer:

| Viewer on | Ground | Underground | Flying |
|---|---|---|---|
| **Ground** | sees | **Churned ground** | Shadow (exists) |
| **Underground** | **Tremorsense** | sees | never |
| **Flying** | **Bird's-eye view** | never | sees |

- **Names:** "digger detection" becomes *churned ground*, "ground detection above" *tremorsense*, and "ground detection
  below" *bird's-eye view*.
- **A sense is something a creature has, not always on.** There are two, and each works in both directions:
  - **Sky Sense:** between Ground and Flying.
  - **Earth Sense:** between Ground and Underground.
- **Two test abilities, one per sense.** Each is a toggle action the player starts with, free, holding its sense while on
  through a new effect entry, `LayerSenseGrant`. The TODO's detection skills can later grant the same senses.
- **Creatures can have a sense from their blueprint.** Fairies have Sky Sense, or they couldn't attack Ground.
- **Without the sense** none of the three looks is drawn. Two things stay for everyone: a flyer's shadow on Ground, which
  is a hint and not enough to target it, and the dimmed Ground floor under a flyer, which shows where it can land.
- **Range:** a sense reaches as far as the player's sight on their own layer (32 tiles), never farther. Tremorsense and
  churned ground don't need light on the other layer.
- **One rule, in Game:** `LayerSenses` answers whether an entity can sense a layer, and whether it senses a given creature.
  The map, the inspector, targeting and the NPCs' attack check all read it.
- **From the player's own layer, sensed is not seen.** The creature can't be selected or named, and inspecting its tile
  adds one line, such as "Something large is moving under this tile."
- **The `^` and `v` badges are removed.**

### 2. The three looks

All three are new modes in the one sprite effect (`SpriteUber.fx`), not separate effect files: the whole UI is drawn in
one pass, and a second effect would break it up.

| Look | Drawn as | Shown for |
|---|---|---|
| Churned ground | The tile's own floor, drawn again with its texture broken up by moving noise, with dark cracks and a soft edge. Neighbouring churned tiles join | Living creatures under a Ground tile the player sees, with Earth Sense |
| Tremorsense | Rings spreading from the creature, lying flat on the ground, wider for a larger footprint and fainter with distance | Living creatures on Ground within sense range (32 tiles), through walls and darkness |
| Bird's-eye view | The creature's sprite or glyph at about 60% size, blurred | Creatures on Ground tiles the player sees, with Sky Sense |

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

- **Two things are required, and both are checked in Game:** the action can target that layer, and its user can sense
  creatures on it (Decision 1). This holds for the player and NPCs, in Target and Ground mode alike.
- **The action's half:** `TargetingSpec` gets **`CrossLayers`**, a set of layers, empty by default. A caster on one of them
  can reach any of them. Magic Missile gets Ground and Flying.
- **The user's half** is asked when the action is confirmed. Missing it is refused before anything is spent, with a message
  that names it: "You can't sense that layer", or "Magic Missile can't reach that layer".
- **A test spell, Earth Missile**, is a copy of Magic Missile whose `CrossLayers` are Ground and Underground. It is an
  ordinary content record, for testing only, and the player starts with it. Magic Missile itself is unchanged by it.
- A set works both ways. A one-way action such as an earthquake (Underground to Ground only) would need more, and waits
  until one exists.
- **The aimed tile's layer decides everything.** The caster is treated as standing at the same X and Y on that layer, and
  range, path and shape resolve there. **The range in tiles is the same as on the caster's own layer**; height adds none.
- **Target mode marks sensed creatures** on another layer, where on the player's own layer it marks seen ones.
- **Walls on either layer block the shot**, so flying over a wall doesn't allow shooting through it.
- A shot meets creatures only on the layer it is aimed at.
- Content checks refuse `CrossLayers` on melee, self-only and caster-anchored shapes.
- The default attack stays on its own layer.
- **Fairies' Magic Missile reaches Ground too**, as their version of the spell inherits `CrossLayers` and they have Sky
  Sense. `RangedAttack` skips targets within one tile, which must not count a player directly below. Flyers are meant to be
  rare but powerful, so any imbalance in testing is accepted and not worked around.
- Item and Action Details show "Reaches: Ground, Flying".
- **Scrolls** follow their spell, so a scroll of Magic Missile reaches both layers too, for a reader with the sense.

### 6. Page Up and Page Down

- **They switch between the player's own layer and any layer the player can sense, armed or not.** With no sense they do
  nothing but show a short message. Admin Mode still reaches every layer.
- **The view is limited to the same range in tiles as the player's own layer**, around the player's X and Y. Beyond it the
  other layer is black. Looking there doesn't mark it explored.
- **What the view shows:** that layer's floor and walls in range, and the creatures on it drawn normally rather than as a
  look, so they can be aimed at.
- **With something armed**, both halves of Decision 5 apply: a sensed layer the action can't reach can still be looked at,
  but aiming there shows the refusal cursor and says why.
- **With nothing armed, the view is for looking.** Inspecting works. A press that would walk, open or attack is refused at
  the cursor, since the tile isn't on the player's layer. WASD still moves the player.
- **The map returns to the player's layer** when an armed action activates, is cancelled or is disarmed; when the player
  changes layer; and when the sense ends. Arming something keeps the layer being viewed.
- With something armed, a click out of range still walks into range, on the player's own layer.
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
- Until Phase 7, a Fairy casts only at a player on its own layer. Before, it cast at one below and the missile stayed overhead.
- Benchmarked headless in Release against the build before it: 1.36 to 1.38 ms a frame standing, 1.64 to 1.61 walking, both
  within run-to-run spread. Baseline: `pre-map-layers`, kept for Phase 8.
- **Check:** ordinary play feels the same, and nothing below or above can be opened.

### Phase 2: changing layer, senses and viewing

- `LayerChange`, its codec, refusals and messages, the two actions, and the map following the player's layer.
- `LayerSenses`, `LayerSenseGrant`, the Sky Sense and Earth Sense toggles, and Sky Sense on Fairies.
- Page Up and Page Down viewing sensed layers in range. The dimmed ground under a flyer.
- **Check:** go up and down everywhere; try to land on a wall and on a creature; change layer during a walk, an attack and
  with a loot window open; stand on lava, then fly. Page Up and Page Down with each sense on and off, and turn a sense off
  while viewing its layer; nothing shows past your own range.

### Phase 3: churned ground

- Texture bounds in the vertex, the shader mode, the inspector line. Remove the badges.
- Benchmark drawing before and after.
- **Check:** ghosts under the floor, one and several tiles wide; no swimming as the camera moves; nothing on unseen tiles
  or with Earth Sense off.

### Phase 4: tremorsense

- **Check:** underground, creatures ring through walls out to 32 tiles with Earth Sense on; chests, piles and flyers don't.

### Phase 5: bird's-eye view

- **Check:** creatures below are small and blurred, with no bits of neighbouring sprites; those in the dark don't show, nor any
  with Sky Sense off.

### Phase 6: falling items and flyers

- **As built:** the hit is an ordinary one, so the creature's own toughness and immunities reduce it (a goblin takes 4). A chest
  or shop below isn't hurt. A drop while flying waits for the action lock as well as taking it; a lit item put down uses the
  lock its own use already took. A corpse with no open ground within 16 tiles stays in the air. The Lantern is an action,
  not an item, so its light stays in the air where it is placed; the idols are the items that fall lit.
- **Check:** drop onto empty floor, a creature, a pile, a chest and a wall; drop a lit lantern; kill a flyer above floor and
  above a wall, then loot it.

### Phase 7: reaching other layers

- `CrossLayers`, its codec, checks, Workshop field and Details line; Magic Missile; Earth Missile; the sense check when aiming; Page Up and
  Page Down while armed.
- Fairies attacking the player on Ground, with their telegraph shown there.
- Tests include a target directly overhead (a path of no length), a Fairy directly above the player, and walls on each layer.
- **As built:** a target that leaves for a layer the shot can't reach before it lands is lost, and the shot lands on the tile
  aimed at. A use is refused before its cooldown, its lock and its cost. A walk into range stays on the player's own layer and
  ends below or above a place the aim is allowed from. Your own windup is drawn on whichever layer is shown, everyone
  else's only on the layer it lands on. Earth Missile is on Shift+V.
- **Check:** Magic Missile up and down, in both targeting modes, over a wall, out of range and cancelled; refused with Sky
  Sense off, and refused at Underground with Earth Sense on; Fireball refuses
  to aim at another layer; Earth Missile the same way between Ground and Underground, refused with Earth Sense off and
  never reaching Flying; Fairies overhead shoot at you, and stop when you go underground.

### Phase 8: measure and document

- A final benchmark against Phase 1's baseline, IMPLEMENTATION-NOTES, CLAUDE.md, and finished TODO entries removed.
- **As built:** simulation +3.2% standing and +3.7% walking, both within the old build's own spread; drawing unchanged within the
  noise. The TODO entries left are layer-change actions, one-way reach (earthquake), digger detection's high level and the
  environmental indicators.

## Answered questions

1. **Which pair can't detect or interact?** Underground and Flying. Shadows on Ground stay.
2. **Show the dimmed Ground floor under a flyer?** Yes.
3. **Does a drop while flying take the action lock?** Yes.
4. **Do Fairies' Magic Missiles reach Ground?** Yes, from the start. Flyers should be rare but powerful, and are built properly
   even if testing is unbalanced meanwhile.
5. **What does aiming at another layer need?** Both the action's reach and the user's sense of that layer (2026-12-23).
6. **Which action tests Ground and Underground?** A test-only copy of Magic Missile, Earth Missile (2026-12-23).
