# Icon art: the look, and how an icon is made (2026-12-26)

Every item, action, modifier, status, menu, currency, container and damage type icon is ours, drawn as an SVG by Claude, 85 in all.
Creatures and the map's art aren't: they come from the packs, and the two styles differ on purpose (IMPLEMENTATION-NOTES "Items drawn with a picture of their own on the map").

**No pack picture is a reference.** The packs' licences allow using and resizing their art, and the user ruled out drawing from it. The
style comes from this page and from our own icons. Image generators (FLUX.2 in ComfyUI, Recraft, Ludo AI, PixelLab) were looked at and
turned down: the user chose drawn vectors.

## Making or changing an icon

- The source is `Content/Spritesheets/crypt-icons/source/<name>.svg`, and `<name>.small.svg` when the 16 and 24 px sizes need a simpler
  drawing. A potion, wand or scroll starts from its family's template there (`potion.template`, ...).
- Add a new name at the **end** of `icons.txt`, so no other icon's cell moves, then run `build-icons.ps1`. It renders with Edge and writes
  one sheet per size (`@16`, `@24`, `@32`, `@36`, `@44`, `@128`).
- Look at `source/check/contact-sheet.png`: every size on both greys, in greyscale and in three simulations of colour blindness. The script
  also reports contrast.
- In the Workshop, make the sprite on the `@128` sheet and add its sizes with "+".
- The art isn't in git ("Sprite packs and what a build copies"), so back it up after a change.

## The look: American traditional tattoo, for a brutal dungeon

- **Flat.** No gradients, glows, soft shading or glossy highlights: at most two flat tones to a form, and a solid black shadow. The first
  pilot was rejected as too bubbly.
- **Bold black outline**, 8 of 128 px round the subject and 5-7 inside it, so it is still a pixel wide at 16.
- **Few colours, far apart:** bone `#f0e0b8`, red `#e2382a`, oxblood `#8a1820`, mustard `#efae2b`, venom green `#8fc22f`, stone `#c2b9a3`,
  plum `#b04fae`, dark teal `#1b3a40`, black `#010102`.
- **Grim subjects:** blood, bone, rot, iron, cracked stone. Nothing cute, round-faced, shiny or modern.
- **Few, large shapes.** What is gone at 24 px is left out. No text or letters. The game draws rarity frames.

**The kind shows before the subject does:**

| Kind | How it looks |
|---|---|
| Action | A full tile: art to all four edges, on dark teal and black, with motion or impact |
| Item | One object standing alone, nothing behind it |
| Modifier or status | One symbol standing alone, simpler than an item |
| Menu button | The same flat red tile with a black edge, and one bone-coloured symbol. No action uses a flat red tile |

**Families.** Every common potion, wand and scroll is its family's one drawing with small changes; a rare one may have its own.

| Family | Always the same | What changes |
|---|---|---|
| Potion | The round corked bottle | The liquid's colour, and a symbol on it |
| Wand | The wooden shaft and grip | The colour and shape of the effect at the tip |
| Scroll | The open parchment | The symbol on it |

## Accessibility

The target is WCAG 2.1 AA, the standard the ADA's web rule names; the ADA has no rule for game icons.

- **Contrast of at least 3:1** (1.4.11) for the shape that identifies the icon, on grey 45 panels and grey 90 cells. Light parts need
  about grey 171. An outline passes on grey 90 only when practically pure black (`#010102`), and never on grey 45, so every icon needs a
  light key shape as well as its outline.
- **Never colour alone** (1.4.1). Variants differ in symbol or shape too, and each icon in a group stays distinct in greyscale and in
  simulated protanopia, deuteranopia and tritanopia. Opposites differ in shape: Ascend and Descend, Grow and Shrink.
- An icon is never the only way to learn what something is: its name and tooltip stay.
