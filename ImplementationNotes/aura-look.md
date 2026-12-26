# Aura look: areas coloured by meaning, and light past the aura (2026-12-24)

**An area on the ground is edged in the colour of what to do about it, whether it is an aura or an enemy's attack, and light is
only lighting.**

- **Four meanings** (`AreaPalette`). Each has a second sign, so colour is never the only one:

  | Meaning | Colour | Second sign | Used by |
  |---|---|---|---|
  | Harmful | Orange | Solid edge, a ring moving outward | Harmful auras, attacks that can be dodged |
  | Harmful, can't be dodged | Magenta | Diagonal hatching | Enemy attacks only: any aura is left by walking |
  | Beneficial | Cyan | Dashed edge, a ring moving inward | Healing Shrine, Holy Ground |
  | Not for you | Pale grey | A thin line, nothing else | Any aura you carry yourself, Dread |

- **Why these colours.** Differences (CIE76) under simulated colour blindness; under about 20 is easily confused. Orange beside
  red falls to 16 for a deutan player and beside green to 16 for a protan one, so neither red nor green is used. The worst pairs
  kept are orange/magenta 30 (tritan), magenta/cyan 39 (protan) and orange/cyan 100 (protan).
- **Game decides the meaning, Presentation the colour.** Each entry states `IEffectEntry.Bearing`; any harmful entry makes an
  aura harmful (`EffectBearings`). `AuraView.BearingOnPlayer` is null for an aura with no effects, which gets no edge, and
  Neutral, "not for you", when nothing it does can touch the player. A source the player carries is Neutral too
  (`PulseSourceReach.CarrierId`), since a source leaves its carrier alone; another's source of the same aura is still harmful.
- **Taken from FFXIV:** a still boundary, a thin line with a gradient fading inward, a nearly clear middle, one ring a second,
  the theme in the fill, and drawn on the floor under everything.
- **An area never colours what is in it** (2026-12-25). Creatures, corpses, items and fixtures are drawn over the area in their own
  colours, taking only the light (`SpriteGlow.LightOnlyAtGroundPoint`, as walls do). They used to be blended with the glow of the
  tile they stand on, which hid an item lying in a healing shrine's area.
- **Left out:** smooth circles (a half-covered tile would look safe), an outline per aura (areas of one meaning share theirs, so
  a lava lake is edged only at its shore), and textured fills (the fill is the aura's own glow).
- **The secondary option wasn't needed:** the soft bleed with a highlight line, had this look read badly.
- **Drawing.** One quad over the floor after the ground image, before ground marks, walls and creatures. `MapAreaTexels` packs each
  tile's meaning and its depth from the edge, and the shader's `AreaIndicator` mode draws line, gradient and ring from it, at a
  constant width in screen pixels. Only tiles the player sees, and no line against a wall. `MapTelegraphTexels` does the same for
  windups through the shared `MapAreaDepths`; the telegraph keeps its rising charge fill.
- **Light** fades by `(1 - (d/r)²)² / (1 + 0.05·d²)` of its power (`LightFalloff`), `d` in straight-line distance and `r` the source's
  size plus the aura's `LightExtension` (`"lx"`, 3 by default). So it is round, passes the aura's edge, and is exactly 0 at `r`. The
  aura's `Falloff` and size stay its effects' alone. An extension of 2 was tried and dropped: Crawler's Light would have been seen
  3 tiles instead of 4. `LightField` counts in 1/32 of a power, whole numbers, so a light taken out leaves exactly what was there.
- **A lake of lights skips its sweeps.** From 64 standing lights, `LightField` counts the walls around the view once
  (`SightBlockerCounts`), and a light with none in its square sees all of it without a line-of-sight sweep. The light is the same
  (`ALakeOfLava_BesideWalls_LightsEachTile_AsEveryLavaTileItSeesWould`).

**Measured** (Release, seed 1, against the commit before; the headless runs simulated the same worlds). Milliseconds a frame:

| | Before | After |
|---|---|---|
| Whole simulation, player walking (headless, 3 runs a side) | 1.15 | 1.19 |
| `SightSystem` in that run | 0.011 | 0.015 |
| Whole simulation, aura stress at 100%, player walking | 6.45 | 6.47 |
| `SightSystem` in that run | 0.185 | 0.229 |
| `SightSystem`'s worst frame, walking through a lake of lava | 11.8-12.9 | 6.6-7.7 |
| Graphics card, a lake of lava in view, 24 px tiles (3 runs a side) | 1.8-2.3 | 1.6-2.1 |
| `Draw.MapWindow` (processor), the same runs | 0.28-0.30 | 0.37-0.54 |
| Graphics card, the same at 64 px tiles (one run a side) | 2.3 | 2.0 |

- **Every windowed run held 60 fps.** The 0.54 is from a run where the whole simulation was slow too; the other two are 0.37 and 0.38.
- **The graphics card's time** is Windows' per-process "GPU Engine" running time over 12 s, on an RTX 5060 at under a third of its
  full clock. It varies more between runs of one build than between the builds, so it shows only that the difference is small.
- **A game's first frames** lay out all the light on code not yet optimised: about 15 ms at worst in `SightSystem`, against 12-13
  before.
