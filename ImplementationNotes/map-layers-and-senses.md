# Map layers: moving between them and sensing them (2026-12-23)

The notes listed after this one cover reaching
another layer, falling, and the three looks.

- **Everything stays on its own layer by default:** aiming, containers and corpses (`ContainerAccess`), paths and auras
  (`AuraLayerTests`). The exceptions are an action's `CrossLayers`, what falls from the air, and light, which Ground and Flying
  share because they share one sight.
- **The Local tier covers every layer** within its radius, so a flyer trading shots with the player acts at full speed.
- **Changing layer is an effect, `LayerChange`,** through the build's one `EntityTeleporter` (`EffectServices.Teleporter`),
  so tiers, auras, terrain contact, a walk and an attack all see an ordinary teleport. It is asked first like a cost: no
  layer that way is `NoLayerThere`, a footprint that doesn't fit is `NoRoomThere`, and nothing is spent.
- **One rule for sensing, `LayerSenses`.** `SenseBetween` names the sense joining two layers; `Senses` asks it for a pair of
  entities, by range between footprints. Ground and Flying share one sight, so Sky Sense also asks `IEntitySight`.
  Outside Game it is read through `LayerSenseView`.
- **Sensed isn't seen.** `PlayerSight` knows nothing of senses, so drops still act only on the player's own layer, and
  Target mode asks `LayerSenses` for a creature on another ("Reaching another layer"). `PlayerMapSight` is what lets a sensed layer be
  drawn and inspected, and its `Version` counts the player's position and senses, since what it shows of another layer
  follows both.
- **Viewing another layer** is only looking. `MapWindow.DecideClick` answers `OnAnotherLayer` for anything but Inspect, and
  `ActionTargetingController.ArmedLayerRefusal` refuses an armed click there unless what is armed reaches it. From its
  hotbar slot, an armed use that covers only the user, or that isn't aimed, still works.
- **Flying has no floor of its own,** so its view reads Ground's cells: floors, black where a wall stands, and one dark wash
  over the whole view (one quad, so no seams between tiles). No walls are planned there: `AreaContentValidation` refuses one on Flying.
- **A toggle that places nothing on a tile is never armed** (`ToggleArming.PlacesOnTile`): a sense turns on at one press in
  Ground mode too, where the Lantern is still aimed first.

**Measured** (Release, seed 1, every phase together against the build before the first). Headless A/B, frames 600-3600: standing
2.923 to 3.016 ms a frame, +3.2% against a 17.7% spread; with `--benchmark-player-walk` 2.825 to 2.929, +3.7% against 4.5%.
Nothing flagged. The builds played different worlds, since creatures on every layer near the player now act at full speed and
Fairies shoot down. Windowed, frames 600-2100, two runs a side, `Shell.Draw` ms/frame: before 0.657 and 0.701, after 0.722 and
0.685, so no difference beyond the noise with no sense on. CPU time only.
