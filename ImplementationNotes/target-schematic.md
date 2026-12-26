# Target schematic (2026-11-27)

**Item Details', Action Details' and the Workshop's targeting preview is a schematic, not a tile grid.**
It draws distances at a few fixed lengths and writes the real values on dimension lines,
like a tube map with a dimension drawing's numbers.

- **Pieces.** `StrokeRenderer` (UIEngine) draws everything: lines, dashed and centre lines, arcs, circles, diamonds,
  arrowheads, centre marks, break marks and hatching, as turned strips on any `ISpriteDrawTarget`.
  `TargetSchematicPlanner` (Presentation, `UI/Targeting`, pure) turns a `TargetingSpec`, the details mode and any placed
  auras into a `TargetSchematic`: strokes (each with a role that picks its colour) and label slots.
  `TargetSchematicElement` draws the strokes.
- **Labels are stats.** Each slot is filled with a stat line keyed `targeting:<label>`
  (`ItemComparisonStatExtraction.ExtractTargetingStats`, `TargetingKeyOf`), so it has a tooltip, a comparison colour
  and Advanced mode's change. Range, area size, cone width and a ring's inner radius are compared; Advanced callouts
  aren't. None of them is a text line any more.
- **Bands, not scale.** `TargetSchematicBands` sets the lengths: path 1, 2, 3 or 4 units, a break mark from range 10,
  shape 1 to 2.5 units. `PlanToFit` stretches the path up to 3x where the row has room, easing it in quarters before
  the unit shrinks (16 px down to 7). The cap is 96 px tall, 200 in Advanced mode.
- **Advanced callouts** appear only when a spec departs from the default (`CalloutsOf`):
  - minimum range, as a hatched zone plus a dimension;
  - hit count, as a ⊗ after any break mark;
  - path end ("Set distance");
  - walls ("through walls" or "bounces ×N");
  - "Required LoS";
  - "Blocked by walls", with a dashed outline;
  - "one target", with a faint shape. Its radius reads "Splash N" in both modes.
  Callouts with no place of their own stack in a column right of the drawing. There is no overall-reach dimension:
  range plus radius says it.
- **Auras.** A used activation's `AuraSourceGrant`s (`ActivatableDetailsSections.AurasPlacedBy`) are drawn where it
  lands, as shaded diamonds under its shape, with the first one's "r N" on its own dimension row. Their sections show
  no reach of their own. A toggle's aura, or one granted with no activator, gets a schematic of its own: the station
  inside the diamond (`PlanAuraReachToFit`). Bands step outermost first, in the aura's glow at its strength there, up to
  6 (`AuraBandColor`); `None` falloff is one flat band. An aura that only gives light is drawn as its light: circles shaded by `LightFalloff`,
  out to its size plus `LightExtension`, which is also its "r N" (`TargetSchematicAura.Reach`).
