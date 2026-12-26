# Reaching another layer (2026-12-23)

**An action lands on another layer only when it reaches there and its user senses it.**
Magic Missile joins Ground and Flying; Earth Missile, a test copy the player starts with, Ground and Underground.

- **Reach is content:** `TargetingSpec.CrossLayers` (`"cl"`), the set of layers a spec joins, none by default. A build refuses
  one that names a single layer, a melee action's, and one laid out around its caster (`TargetingContentValidation`).
- **One answer, `TargetResolution.LayerAimRefusalOf`** (`OutOfReach`, `NotSensed`), read by aiming, NPCs, the walk into range
  and the use itself (`IActivationUse.IsAimedInReachOfLayer`, asked before cooldown, lock and cost).
- **The aimed tile's layer decides the rest.** `Resolve` treats the caster as standing at the same X and Y there: same range, no
  cost for height, and only creatures on that layer are met. Walls on either layer stop it (`AimWalls`, over Engine's
  `MergedLayerSightBlockers`). `Resolve` asks reach but not the sense, so losing the sense mid-windup doesn't void a shot;
  a marked creature that goes where the shot can't reach is lost, and it lands on the aimed tile.
- **Straight up or down is a path one tile long** (`TargetPathRequest.IsFromAnotherLayer`). On one layer an aim at the caster's
  own footprint has no direction and meets nobody, which left whoever was overhead untouched.
- **Marking another layer's creature takes sensing it** (`LayerSenses.Senses`), where one on the same layer takes seeing it.
- **A walk into range stays on the walker's layer** (`PathGoal.AimingAt`'s `walkerLayer`), so its destination and its aimed tile
  may differ in layer.
- **The player's own windup is drawn on whichever layer is shown,** since the map returns to theirs as it starts. Anyone else's
  is drawn only on the layer it lands on.
- **Measured** (headless Release A/B, seed 1, frames 600-3600): all systems 2.801 to 2.849 ms a frame, +1.7% against a 2.4%
  spread, nothing flagged. The two builds played different worlds, as expected: Fairies can now attack from the air.
