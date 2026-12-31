# Remove XNA from Game and Presentation

(TODO.md "Remove XNA from Game and Presentation, starting with a colour wrapper". Planned 2026-12-26 against commit
`4d04637f`. **Awaiting review: the decisions below are proposals.**)

Goal: the framework (`FNA.NET`, and `FNA.NET.FontStashSharp`, which is built on it) is named only by UIEngine and by the
classes that host a window, so it can be updated or swapped in one place, and the build refuses anything else.

Five phases. Phase 1 frees Game and is worth doing alone. Phases 2-4 free Presentation a kind of type at a time, and
phase 5 locks it. Each phase builds, passes every test and can be played, so work can stop after any of them.

## What exists today, checked in the code

Files importing `Microsoft.Xna`: Game 33, Presentation 154, UIEngine 141, Cadence Workshop 34, the game's Workshop 18,
GameShell 3, the test-fixture mods 1; `Tests` 245, `Workshop.Tests` 21, `Tests.Support` 1.

- **Game uses `Color` and nothing else.** Its operations: 16 or so named colours, `Lerp` (`CoreModule`'s glyph merge),
  the byte and float constructors (`Tomes`, `ContentColors`, `LightField`), `R`/`G`/`B` and `PackedValue`.
- **Engine already stores colours as a packed `uint`** (`ComponentPropertyValue.PackedColor`, `ContentField.Color`,
  `TextColorReference.FromPackedRgba`), red in the low byte. Snapshots and content files hold that number.
- **The component property generator recognises the type by name**: `ComponentPropertyModelBuilder` matches the string
  `"Microsoft.Xna.Framework.Color"`, and the code it generates is `new Color { PackedValue = ... }`.
- **Presentation** (word counts, so slightly high): `Vector2` 675, `Color` 407, `Point` 175, `Rectangle` 100, `GameTime`
  57, `Keys` 49, `SpriteFontBase` 30, `GraphicsDevice` 27, `Texture2D` 26, `MathHelper` 23, `KeyboardState` 15,
  `RenderTarget2D` 2, `SpriteEffects` 2, `Viewport` 2.

Four things the TODO entry doesn't have:

1. **Dropping Presentation's package reference enforces nothing by itself.** NuGet packages flow through project
   references, so Presentation would still compile against the FNA that UIEngine references. (Game is different: Engine has
   no FNA, so dropping Game's reference is enough.)
2. **`GameTime`** is in the signature of every element's `Update` and `DrawContent`. Only its total, its elapsed time and
   `IsRunningSlowly` are ever read.
3. **FontStashSharp** is XNA by another route: `SpriteFontBase.MeasureString` returns XNA's `Vector2`.
4. **The hosts must keep FNA**: `GameLoop` (GameShell) and `WorkshopHost` (Cadence Workshop) derive from
   `Microsoft.Xna.Framework.Game`. So "only Engine and UIEngine" becomes "only UIEngine and the hosts", and Engine itself
   stays without FNA, as it is now.

## Two mechanisms, tried in a scratch project

Both were built with this repo's FNA version and SDK, outside the repo.

- **A project-wide alias beats an imported namespace.** `<Using Include="Engine.Drawing.Color" Alias="Color" />` in a
  `.csproj` makes `Color` the engine's in every file, even one that imports `Microsoft.Xna.Framework`, with no ambiguity
  error. This matters because 52 Presentation and 60 UIEngine files use `Color` alongside `Vector2`, `Point` or
  `Rectangle`. Each type can then change on its own, mostly without touching those files. The aliases are scaffolding,
  replaced by ordinary `using`s in phase 5.
- **`PrivateAssets="compile"` on UIEngine's packages closes the leak.** A project that references UIEngine then can't name
  an XNA type (CS0234), or use a UIEngine member that exposes one (CS0012). The DLLs still reach the output folder.

## Decisions to confirm

1. **UIEngine's API takes the engine's types, rather than Presentation converting at each call.** The TODO entry has
   UIEngine converting where it draws. Converting any earlier would put hundreds of throwaway conversions in Presentation,
   to be deleted again later. Conversion then lives only where FNA or FontStashSharp is called.
2. **The colour is `Engine.Drawing.Color`**: a 4-byte struct over one packed `uint`, with XNA's member names and exactly
   its arithmetic. It carries all of XNA's named colours, not only those used now, because mods name them too.
3. **`Vector2` becomes .NET's own `System.Numerics.Vector2`**, not a type of ours. It has every member used here (`Zero`,
   `One`, `UnitX`, `Min`, `Max`, `Distance`, `Lerp`, `Dot`, the operators), the same two-float layout, and nothing to maintain.
   *Alternative:* an engine type, for one consistent family, at the cost of writing and testing it.
4. **`Point` and `Rectangle` are our own, in `UIEngine.Geometry`**, with XNA's members. .NET's `System.Drawing` versions
   lack `Center` and name `Intersects` differently. They go in UIEngine, not Engine, because nothing below UIEngine uses them.
5. **`Keys`, `KeyboardState`, `PointerCursor` and `FrameTime` are ours, in UIEngine.** `Keys` keeps XNA's numbers, so
   converting one is a cast. `EngineTime` isn't reused for `FrameTime`: it carries the simulation's frame count, which the
   Workshop has none of.
6. **Fonts and textures are handles** (`UiFont`, `UiTexture`) whose FNA object is internal to UIEngine.
7. **The Workshop's tabs are freed too** (`Builders`, and Cadence Workshop apart from its host). They sit on the same
   UIEngine API, so they have to change with it anyway. *Alternative:* leave them their FNA reference and guard only Game
   and Presentation, which saves little.

## Phase 1: the colour, and Game free of XNA

1. **Add `Engine.Drawing.Color`** (`Cadence/Engine/Drawing/Color.cs`): `PackedValue` settable, `R`/`G`/`B`/`A`; the
   integer constructors (clamped) and float constructors; `Lerp`, `operator *`, `FromNonPremultiplied`, equality,
   `ToString`; the named colours. No `Vector3`/`Vector4` members: the few places that use those are drawing code, and get
   UIEngine extensions.
   - Rounding is part of the contract. Measured from FNA: floats and scaling truncate (white * 0.5 is 127, and 0.999 gives
     254), `Lerp` truncates and clamps its amount, and scaling past 255 stops there.
2. **Test it against XNA's** in `Tests`, which keeps FNA: every named colour by reflection, all 256 values through each
   constructor and `operator *` at a spread of factors, `Lerp`, and size 4.
3. **The generator** matches `Engine.Drawing.Color`, along with its stub in `Analyzers.Tests`. Do this in the same step as
   `GlyphComponent`: a colour type it doesn't recognise has no property shape.
4. **Game**: swap the `using` in its 33 files, drop `FNA.NET` from `Game.csproj`, and fix `UndeclaredTagItemModule` in the
   fixture mods. `ContentColors` keeps writing the same `uint`.
5. **UIEngine, Presentation, both Workshop projects, GameShell and the tests**: add the alias. Fix by hand the roughly 25
   fully qualified `Microsoft.Xna.Framework.Color` uses and the calls into FNA:
   - `SpriteEffectBatch`: `font.DrawText`, `IFontStashRenderer.Draw`, the `ToVector3` effect parameters;
   - `GraphicsDevice.Clear`, in `MapTileLayerCache` and the hosts.
   - `SpriteEffectVertex` holds the engine colour directly (same four bytes, so no shader or `Version` change), and
     `Texture2D.SetData` should take an engine `Color[]` as it is, being generic over structs. **Check that first**, by
     running the game. If it refuses, reinterpret the span; never copy, since the light and glow textures are uploaded often.
6. **Guard**: `Game_DoesNotReferenceXna`, beside `Game_DoesNotReferenceSpriteFormat`.

*Check in game:* the map with auras, light and darkness, terrain glyphs, item rarity tints, coloured text, a floating
damage number; in the Workshop, a colour field edited, saved and reopened, with no change to a content file that wasn't
edited.

## Phase 2: vectors, points and rectangles

1. Add `UIEngine.Geometry.Point` and `Rectangle`, tested against XNA's for `Contains` (its exclusive right and bottom
   edges), `Intersects`, `Intersect`, `Union`, `Inflate`, `Center` (integer division) and `Empty`, including negative and
   zero sizes.
2. Alias `Vector2`, then `Point` with `Rectangle`, one build each.
3. Replace `MathHelper` with `Math.Clamp`, `float.Lerp`, `MathF.PI` and `MathF.Tau`. Two traps: `Math.Clamp` throws when
   the minimum exceeds the maximum, where `MathHelper.Clamp` doesn't, so check each of the 17 calls; `SmoothStep` has no
   .NET equivalent and needs a small helper.
4. Convert at the edge: drawing textures and strings, `MeasureString`, effect parameters, the mouse position.
   `SpriteEffectVertex` keeps its layout.

*Check in game:* dragging, resizing and scrolling windows, clipped lists, tooltips at screen edges, picking tiles at
several zooms, right-drag panning, the isometric view; the Workshop's sprite sheet and area map.

## Phase 3: keys, cursor and frame time

1. `UIEngine.Input.Keys` and `KeyboardState`, with XNA's `params Keys[]` constructor and `IsKeyDown`, so the tests that
   build states change only by alias. `UiInputController.Update()` converts once a frame, at `Keyboard.GetState()`. Mouse
   state never leaves the controller but for `FrameKeys.Begin`, which reads its middle and side buttons, so it stays XNA's.
   - The conversion asks FNA about each key, which allocates nothing. Our `KeyboardState` can also list its pressed keys
     without an array, removing the per-frame allocation in TODO.md "Targeted key-press routing instead of a full-keyboard
     scan". Update that entry if so.
2. `PointerCursor` replaces `MouseCursor` in `Element.PointerDragCursor`, and `UiInputController` maps it to FNA's.
3. `UIEngine.FrameTime(Total, Elapsed, IsRunningSlowly)` replaces `GameTime` in every `Update`, `DrawContent` and
   `DrawLabels`. The hosts build it from FNA's. This is a rename across about 100 source files, so do it alone, as the
   last step of the phase.

*Check in game:* WASD with and without Shift, dodge, every hotbar row, Space, Home and Page Up/Down on the map, F3 and F12,
typing, Tab and Ctrl+A in a search box, resize and refusal cursors, a pulsing glow, the camera following the player.

## Phase 4: fonts, textures and the device

1. **`UiFont`**: `LineHeight`, `FontSize`, `MeasureString`. `FontService.GetFont` must return the **same instance** for a
   size every time. `KeyedCache` keys and the measurer dictionary compare fonts by identity, so a fresh wrapper per call
   would rebuild text every frame. Test that.
2. **`UiTexture`**: `Width`, `Height`, `Dispose`, for `ISpriteDrawTarget`, `SpriteEffectGlow`, `SpriteEffectArea` and
   `SpriteEffectChurn`. The batch still compares the underlying textures when it splits runs, so draw call counts don't change.
3. **One uploader.** `MapAreaTexture`, `MapChurnTexture`, `MapGlowTexture`, `MapLightTexture` and part of `MapGameOverlay`
   each make a texture, remake it when resized and upload it when rebuilt. Put that in one UIEngine class, `TexelTexture`.
   What decides a rebuild stays in Presentation, and so do the overlay's three textures in flight.
4. **Move `MapTileLayerCache`'s device work into UIEngine** as a cached image, generic over its key (`MapImageKey` here).
   Keep its render target handling as it is: `PreserveContents`, the `IsContentLost` check, restoring the previous targets.
   `MapGroundRing` makes its texture through `TexelTexture`.
5. Give `UiRenderService` a `ScreenBounds` for the two `Viewport.Bounds` reads and a "has a device" answer for
   `MapRenderer`'s two null checks. Drop the two `SpriteEffects.None` arguments with an overload.
6. Make `UiRenderService.GraphicsDevice` internal. What still needs it, in the hosts or the Workshop, is handed it by the host.

*Check in game:* walking and panning, so the cached images rebuild; lava, light and sound rings, burrowed movement,
telegraphs and their fills; resizing the window; alt-tabbing out and back; floating text and every badge and countdown.

## Phase 5: lock it

1. Set `PrivateAssets="compile"` on both packages in `UIEngine.csproj`. Remove both from Presentation and Builders. Keep
   `FNA.NET` in GameShell, the Workshop projects with a host, and the test projects (add it where it only flowed in before).
2. Replace the aliases with ordinary `using`s, and check no `Microsoft.Xna` or `FontStashSharp` import is left outside
   UIEngine, the hosts and the tests.
3. **Guards**: `Presentation_DoesNotReferenceXna` (FNA and FontStashSharp), the same for Builders, and a source check that
   in Cadence Workshop and GameShell only the host files name XNA, since those projects must keep the package.
4. **Docs**: the layer rules in the root `CLAUDE.md`; the area files for UIEngine, Presentation and Game;
   `ImplementationNotes/component-property-tables.md` (it says "FNA's" colour) and `loading-content-by-id.md` (it gives XNA's
   `Color` as one reason definitions stay in Game; the other reasons still stand); a new note with the decisions and
   measurements. Then delete the TODO entry and this plan.

*Check in game:* a full rebuild from clean output folders, then start the game and the Workshop, and Play from the Workshop.

## Performance

The limit is a steady 60 fps, and nothing here should add a per-frame allocation. The places that could cost something are
the quad and glyph paths in `SpriteEffectBatch` (phases 1, 2 and 4) and texture uploads (phases 1 and 4). Run the
`phase-performance-testing` skill before phase 1 and after phases 1, 2 and 4, windowed with `--benchmark-camera-pan`, since
drawing doesn't happen headless. Add one headless A/B for phase 1, the only phase that touches the simulation.

## Risks

- **A mistake in our `Color` or `Rectangle` arithmetic shows up as a slightly wrong shade or a one-pixel gap**, which is
  easy to miss by eye. The tests against XNA's own types are the real check, so they are written first.
- **Large mechanical diffs**: phases 2 and 3 touch most of UIEngine and Presentation, and will conflict with other work
  in progress there. Start each from a clean tree, and commit after each numbered step.
- **Mods**: a mod that names XNA's `Color` stops compiling. There are no released mods; the fixtures are fixed in phase 1.
