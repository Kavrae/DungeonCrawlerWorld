# The sprite effect: shaders, SpriteEffectBatch, the gradient glow and outlined map text

Landed 2026-10-22 (child 7 of `EPIC-sprites-ui-engine-and-dev-tools.md`, Phases 0-4);
the whole UI moved onto it 2026-10-23 (7.2); glows, clipping and the map's targeting
overlay moved into it 2026-10-23/24 (7.3). Everything draws through one shader of UIEngine's
own, in one pass; nothing in the UI uses `SpriteBatch`, and nothing ends the pass to scroll or clip.

- **Compiling shaders.** FNA (FNA.NET 2.1.2, FNA 25.06, SDL3 GPU) loads D3D9 `fx_2_0` effect binaries, which only the Windows
  SDK's `fxc` compiles (MonoGame's `mgcb` output can't be loaded; its tools were removed). `Cadence/UIEngine/Shaders/*.fx` are
  compiled to `.fxb` and checked in with the source's SHA-256 (`.fxb.sha256`); UIEngine.csproj's `CompileSpriteEffects`
  recompiles a source whose hash changed when `fxc` is found (the SDK's newest through the registry, or `-p:FxcPath=`) and
  fails the build when it isn't. Hashes, not timestamps, because a checkout resets timestamps; `.gitattributes` keeps the
  three file kinds byte-exact (`core.autocrlf` would otherwise change the source's bytes). Every pass is `vs_3_0`/`ps_3_0`.
- **Backends.** Phase 0 checked everything on SDL3 GPU / Vulkan (the default), D3D11 and OpenGL (`FNA3D_FORCE_DRIVER`).
  SDL3 GPU's Direct3D 12 can't start in this FNA build at all ("Required shader format ... not provided"), shaders or not.
- **Where the shader lives.** The core sprite effect (`SpriteUber.fx`) is embedded in UIEngine.dll: it is half of a contract
  whose other half is the vertex layout, so they are built together and any Cadence game gets it with no content step. Game
  and mod effects load from content (`SpriteEffectService.Load`, `Content/Effects/*.fxb`). A content `SpriteUber.fxb`
  replaces the embedded one only if its `VertexVersion` parameter equals `SpriteEffectVertex.Version`; otherwise
  one `Console.Error` line names the file and both versions.
- **A batcher of our own, not packed colours.** `SpriteBatch`'s vertex is one RGBA8 colour, too small for tint, alpha and the
  per-sprite settings, so the map draws through `SpriteEffectBatch`: deferred quads in call order, flushed per texture run as
  `SpriteBatch` does, each corner a `SpriteEffectVertex` -- `SpriteBatch`'s position, premultiplied colour and texture
  coordinate, plus a `Vector4` style (`SpriteDrawStyle.ToVertexStyle`): mode, glow, ground row, outline layer. No field is
  spare; the next per-sprite setting adds a vertex attribute and a new `Version`. Corners follow FNA's `SpriteBatch` exactly
  (`SpriteEffectQuads`: origin normalised by the source, a flip swaps texture coordinates and never mirrors the origin).
- **The whole UI is one pass through the effect** (7.2, 2026-10-23). Until then windows drew on `SpriteBatch` and the map
  switched to the batch for its own pass, so outlined text outside the map stayed nine `DrawString`s a string. Moving only
  text would have meant switching passes per string (two flushes each) or queueing text to draw later -- out of order, a
  lower window's text over the window above it. Mainstream engines don't separate text at all (Unity's canvas, Unreal's
  Slate, Godot, Dear ImGui: one shader for sprites and text, order from submission, batching that never changes what is on
  top), so the UI's pass became the batch: `UiRenderService.BeginFrame`/`EndFrame` bracket the frame, `Batch` is the only
  batch, and `PushRenderState`/`PopRenderState` ended and began it as they did the `SpriteBatch` until 7.3 (`SpriteBatchRenderer`,
  `SpriteBatchDrawTarget` and `ContrastTextRenderer.DrawCopies` are gone). `SpriteDrawTargetExtensions` gives any
  `ISpriteDrawTarget` `SpriteBatch`'s `Draw`/`DrawString` shapes with an optional style, so the conversion was a type change
  at each call site; the helpers stay generic over the target so tests can record draws. The map sets the batch's `Glow`,
  draws, and clears it, which draws nothing: each quad that reads a glow or a tile overlay is drawn under the one it was
  queued with, and the batch flushes only when a quad reads a different one from those queued (`QueueWhatStyleReads`). Every UI pixel goes through the uber shader on purpose: a plain-draw shader would end a run at every plain/styled
  boundary, and the UI interleaves them (an icon, its outlined text, the next icon); an unlit, unoutlined draw costs one
  texture read and a few compares on flags uniform per quad. If a GPU capture ever shows the UI's shader time mattering,
  the first step is a branch-free plain technique from the same `.fx`, chosen per flush when every quad in it is plain (no
  extra flushes). `UiDrawsThroughTheSpriteEffectArchitectureTests` fails any code line in UIEngine, Presentation or either
  Workshop that names `SpriteBatch`.
- **What 7.2 measured** (windowed Release, seed 1, frames 600-3600, three interleaved pairs against a saved build of the
  commit before, `-SaveBaseline -BaselineName pre-ui-batch` then `-ExePath`): total draw (`Shell.Draw` + `SpriteBatch.End`)
  medians 0.656 to 0.445 ms/frame (-32%; per pair -47%, -6%, -32% on a noisy machine, -6% the pair whose simulation cost
  matched); the static HUD (hotbar, bars, status effects -- where the outlined text is) 0.096 to 0.050 (-48%); the map
  window 0.490 to 0.347, since it no longer ends and restarts the pass around itself. The headless `-Compare` simulated the
  same world at the same cost. The `GameLoop/SpriteBatch.End` row keeps its name and now times `EndFrame`.
- **The render state is its own service** (2026-10-23). The device, both batches, the unit rectangle, the render-state
  stack and the effect pass lived on `ElementPoolService` -- the pass went there because the stack it ends and restores
  did -- until they moved into `UiRenderService`. Every element takes it as a fourth constructor argument (`Element`
  exposes it as `Render` for the `IElementContent` it hosts), as does every factory; it is not handed on through the pool,
  which would hold a dependency it never uses and hide the one every element has. `DropdownController`, `MapRenderer`,
  `UiLayerHost` and the hosts' frame reset, which used the pool only to draw, take it directly.
- **Elements take `ElementServices`** (2026-11-07). The font service, the pool and the render service travel together as
  an element's one first constructor argument (`ElementServices`, one per host on `UiEngineContext`; `Element.Services`
  hands it on), replacing three arguments every element and factory repeated. A registration helper was considered and
  rejected: C# can't partially apply a constructor, so a helper's lambda still named all three. The pool still holds
  neither fonts nor rendering, and a non-element (`DropdownController`, `MapRenderer`) still takes only what it uses.
- **The drawing helpers hold nothing** (2026-10-23). `LabelRenderer` was the one helper built as an instance and handed to
  every element, and only for its cache of each glyph's ink centre -- a fact about a font, not about drawing. The cache is
  the font's `FontStashTextMeasurer`'s (`GetInkCenterAtOrigin`, beside its widths), so `LabelRenderer` is static like
  `SpriteOrGlyphRenderer`, `SpriteRenderer`, `ContrastTextRenderer` and `GlowRenderer`, and centring takes the measurer:
  `LabelRenderer.DrawCentered(target, fontMeasurer, ...)`, `SpriteOrGlyphRenderer.Draw(..., glyphFontMeasurer, ...)`. A
  caller keeps the measurer where it kept the font (`FontService.GetTextMeasurer`, one per font, kept), so every caller
  shares one cache per font where two panes once each built their own.
- **Text through the batcher.** FontStashSharp offers two renderer interfaces; its quad-level `IFontStashRenderer2` measured
  ~30% slower than `SpriteBatch` text, its sprite-level `IFontStashRenderer` the same, so the batch implements the latter.
  Sprites cost ~10 ns more each than on `SpriteBatch` (a 40-byte vertex against 24); unturned, unflipped ones take a direct path.
- **Measuring draw.** Compare total draw (`Draw.GameLoop.Shell.Draw` plus `GameLoop/SpriteBatch.End`), not one window's
  row: on the shared batch an element's quads are flushed by whichever element next ends the batch, so part of their cost
  is counted elsewhere. A same-sitting before/after: save the before build with the benchmark skill's `-SaveBaseline
  -BaselineName <name>` (or `git archive HEAD | tar -x -C Log/b7` and build it -- a short path, since the spritesheets
  break Windows' 260-character limit under the scratchpad), then run it with `-ExePath` interleaved with the current build,
  in Release. The windowed benchmark times the CPU only; the shader's cost needs a GPU frame capture (RenderDoc, PIX).
- **Corpses desaturate** (`SpriteDrawMode.Desaturate`, `MapVisual.DrawStyle`): grey at their luminance, fully, chosen over
  partial or darkened; the looted loot bag badge desaturates the same way.
- **The glow is light, not an overlay.** `MapGlowTexels` builds one texel per tile (premultiplied, transparent where no aura
  reaches or off the map) over the grid plus a 3-tile margin (the walk's overscan of 2, plus 1 for filtering), into a texture
  `MapRenderer` rebuilds when the grid or `AuraView.Version` changes. `SpriteEffectGlow` maps draw space to texels so a
  tile's centre is its texel's centre (an affine `SpriteEffectTileTransform`, the inverse of the camera's
  `TileScreenTransform`, so any projection's grid reads it; the tile overlay uses the same, with its tile's screen size
  beside it for a fill's rise and a ring's depth); the effect reads it with linear filtering (its own `sampler_state`), so light shades
  smoothly, and lights nothing where the read point's own tile is unlit, so the gradient stops in a hard line at an aura's
  last tile, on purpose. Floors and wall faces (the ground image as blitted, the fill, and live face overhangs, so a face
  looks the same cached or live) read it per pixel; anything else standing -- occupants, glyphs --
  no longer reads it at all ("Aura look"). Wall tops, health bars and badges are unlit (the overlay used to tint them).
  The cached terrain image is two: the ground (lit as blitted) and the tops (unlit). Each aura's opacity at full power is
  its own, `AuraDefinition.GlowOpacityMultiplier` (content key `go`, default 0.5; lava 0.75), averaged by power where auras
  overlap.
- **Outlined map text is two draws per glyph, not nine.** One draw per glyph matched the nine at 18-36 px but not at 12 px
  (close glyphs' outlines covered a neighbour's fill) nor faded (eight faded copies compound to a near-opaque body). So
  `SpriteEffectBatch.DrawOutlinedString` keeps the nine's order: the string's outline layer (`OutlineOnly`; quads grown a
  texel and a pixel -- FontStashSharp's atlas leaves a wider gap between glyphs -- painted black at
  `1 - product(1 - alpha * neighbour)`, neighbours found from `ddx`/`ddy` of the texture coordinate), then its fill. It
  matches the nine within 2/255 on all three backends at 12-36 px and faded. 300 outlined labels: 0.063 ms against 0.277.
  Since 7.2 every outlined string in the UI is drawn this way (`ContrastTextRenderer.Draw` hands it to the target's
  `DrawOutlinedString`); the nine copies are gone.
- **Pixel-exact is not a goal** (7.3, the user's rule): when drawing moves into the shader, a faster or smoother look wins
  over matching the old quads, as long as it tells the player the same thing.
- **A glow is one quad** (7.3 Phase 1). `GlowRenderer`'s `InteriorFade`/`ExteriorFade` were five 1 px rectangular rings of
  four edge rectangles each (20 quads; 40 for the double glows on attention and compare-eligible cells). They are now one
  quad of the unit rectangle in `SpriteDrawMode.FadeInward`/`FadeOutward`, the depth (`FadeRingCount`, 5) in the vertex's
  spare style byte: the shader finds each pixel's distance to the edge from the texture coordinate over its `ddx`/`ddy` and
  fades linearly from `FadeMaximumAlpha` to nothing -- the rings' alphas at every pixel centre at 1:1. Inward leaves the
  first pixel clear (a window's 1 px border sits there), as the rings did. Corners were tried rounded and kept: the
  distance to the clear area (inward) or the rectangle (outward) is Euclidean.
- **Clipping is per quad, not a pass** (7.3 Phase 2). Every scrollable element used to end and restart the batch up to
  four times (a viewport and transform around its content, a scissor around its children). Now each quad carries a clip
  rectangle (`SpriteEffectClipRectangle`, four shorts; vertex 36 bytes) and the shader discards outside it, and the batch
  holds a `DrawOffset` added to positions as they are queued -- `CameraTransform` was only ever a translation. So
  `UiRenderService.RenderState` is `(DrawOffset, ClipRectangle?)`, push and pop set them on the batch without ending it,
  and the device's viewport and scissor are the screen's all frame. A quad wholly outside its clip is never queued. A glow
  or tile overlay set while the offset changes moves with it, and what was queued before keeps the placement it was queued with.
  **MojoShader refuses `texkill` straight from an input register** (`clip(input.ClipDistances)` compiled under `fxc` and
  crashed the game at load); the shader discards on a computed minimum. No test loads the effect, so a shader change is
  only proven by running the game -- the windowed benchmark caught this one.
- **The map's targeting overlay is one quad** (7.3 Phase 3). `MapGameOverlay` drew a wash per tile, a backdrop and a fill
  per telegraphed tile, and the selection ring's 20 quads per selected tile. It now writes each tile's layers into
  `MapOverlayTexels` -- five texels a tile (`SpriteEffectTileOverlay`): a wash (every flat wash and charge backdrop
  composited in order), two fills (the two nearest to resolving, larger first), a ring, and the fractions -- uploads them
  and draws one quad in `SpriteDrawMode.TileOverlay`, whose pixels read their tile's texels point-sampled and lay them
  over each other; a fill's top edge is anti-aliased over a pixel and the ring is `FadeInward`'s. **Uploading one texture
  every frame stalled the CPU** (map draw +73% in a matched pair): the GPU may still be reading it from the frame before.
  Rotating through three (`TexturesInFlight`) removed it -- the rule for any texture written every frame.
- **What 7.3 measured** (windowed Release, three interleaved pairs per phase against a saved build of the phase before):
  every phase level in the default view, which has few glows, scrollable windows or telegraphs; the headless `-Compare`
  simulated the same world each time. The gains are in the cases the default view doesn't show (an inventory full of
  compare glows, a long scrolled tab, a crowd of telegraphs), checked by eye.
- **No tilemap shader** (7.3 Phase 4). Rebuilding the cached terrain image on a camera step (a probe scrolling one tile
  every 10 frames, then reverted): 0.6-0.9 ms at the default zoom (worst 2.5), 1.7-2.2 ms at Neighborhood (worst 5),
  5.6-6.7 ms at Borough (worst 14). A per-tile lookup shader can't take sprites reaching two tiles past their own, faces and
  tops, and live overhangs without becoming a second renderer; scrolling the cached image and redrawing only the exposed
  strip would be the fix if one were needed. None is: the zoom levels are gone (a sliding scale with no use in the game),
  and at the game's 36 px a camera panned at running speed costs 0.100 ms/frame of rebuilds
  averaged ("Map projection").
