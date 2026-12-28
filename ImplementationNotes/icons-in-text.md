# Icons in text (2026-12-25)

A sprite can stand in any formatted text. The first use is a damage type's icon before its
name, so a player who can't tell the colours apart can still tell the types apart.

- **An icon is one ordinary character with a style.** `FormattedTextBuilder.AppendIcon(spriteId, glyph, style)` appends the
  glyph with `TextStyle.Icon` set. So `.Text`, search, sort, copy, the caret and cutting need no special case, and the glyph
  is what is drawn when there is no sprite. Rejected: an image run that `.Text` leaves out, which would have made every
  index into the text need translating.
- **An icon is a square as tall as the line** (`ITextMeasurer.IconWidth`), with or without its sprite, so a line is the same
  width whichever art is installed.
- **Layout.** No line breaks between an icon and its word. A line ends with an icon only when it has room for nothing else.
  Icons side by side stay separate. "..." after one is ordinary text, and so is what is typed after one.
- **Drawing.** A sprite keeps its own colours, has no outline, and is grey in a disabled control. A glyph takes the text's
  colour, never bold.
- **A sprite shown at text size is shrunk ahead of time** (`SmallSprites`, `SpriteSheetService.GetSmallSprite`). Sampling a
  mipmapped sheet at 14 px blends two copies, neither of that size, and looked fuzzy beside the text. Each pixel is instead
  the average of exactly the art it covers, worked out once per sprite and size from the sheet's file. The cell's empty
  margins are cut off first, so the figure fills its square. A sprite with sizes
  ("Sprite fit outside the map") is shrunk from its nearest larger one, a simpler drawing for some. Extra sharpening was
  tried and left out: it made the poison sprite noisy. A sheet is decoded once for
  all the small sprites a window makes from it (`DecodedSheets`, held weakly). They never share the pixels the sheet's own texture
  is made from: `SmoothTextures.WithMipmaps` premultiplies those in place.
- **Measured** (Release, 5,000 formatted cells, layout and draw calls without the graphics card's part): no difference beyond
  the noise between runs. A laid-out cell takes about 530 bytes more. The `ListView` benchmark above was not repeated.
