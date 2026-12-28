# Formatted text (2026-12-01)

One text can hold bold, italic, underlined, struck-through and coloured parts, on one line or
wrapped, in every UIEngine control.

- **The value is `FormattedText`** (`Engine.Text`): immutable, the plain characters (`.Text`) plus sorted style ranges.
  Searching, sorting, saving and copying use `.Text`. A `string` converts to one and **is never read as markup**, so a
  name or typed text is safe anywhere. `null` stays null only through `FormattedText?`: where a `FormattedText` meets
  `null` in `?:`, `??` or a `switch`, write `default(FormattedText?)` (the nullable warning fails the build otherwise).
- **Markup is asked for.** `Parse` reads authored text. `Format($"...")` reads the literal parts and inserts each value
  as it is (a `FormattedText` value keeps its formatting). `FormattedTextBuilder` needs no markup. When the result is
  itself kept as markup, such as a generated description, put names in with `EscapeMarkup` (tomes, loot boxes).
- **The tags** are BBCode: `[b]`, `[i]`, `[u]`, `[s]`, `[color=Name]`, `[color=#RRGGBB]` or `#RRGGBBAA`, each closed by its
  own name, the last opened first; `[[` is one `[`. A mistake is shown as written and never throws. `TryParse` lists them.
- **A colour name stays a name** until it is drawn, when `TextColorPalette` (`ElementServices.TextColors`) gives its
  colour. A name with none is drawn in the text's own colour and reported once. So a palette change needs no new layout.
- **`TextLayout` is the one layout**: single line, cut with "...", hyphenated wrap (read-only text) or exact wrap
  (`TextBox`). Every line is as tall as the regular face's, a change of style is never a place to break, and no line,
  click or caret lands inside a character (`TextCharacters`: Unicode grapheme clusters). It maps points to characters
  and back. A holder keeps it in a `TextLayoutCache`, so nothing is parsed or laid out per frame.
- **Faces** are `FontFamilyFiles`, the host's (`GameFontFamily`): Droid Sans, Droid Sans Bold, and either slanted for
  italic, because Droid Sans has no italic. A face falls back to the regular face first, then Japanese and Symbola. The
  bold file has only 207 characters, so bold text can show one letter at normal weight. Faces share a baseline.
- **`TextLayoutRenderer` draws every layout**, snapped to whole pixels once for the block, all outlines before any
  fill. A disabled control ignores the text's colours.
- **Text can hold a sprite**: see "Icons in text".
- **Controls take `FormattedText` wherever they show words** (`ControlsTakeFormattedTextArchitectureTests` lists each
  `string` left, with why).
- **The spaces that end a paragraph stay on its last line**, however many there are, so they can run past the box. A
  multiline `TextBox` draws its caret and highlights no further than its right edge, while every index stays its own,
  and a `TextWindow`'s sideways scroll range leaves them out (`TextLayout.DrawnWidthWithoutTrailingSpaces`).
- **Text boxes** keep their formatting through edits and undo. Typed and pasted text is never read as tags, and takes
  the style of the character before it. Copy and Cut give plain text. A frame's typed text arrives as one string with no
  half of a surrogate pair: FNA raises each `char` on its own, and measuring half an emoji throws in FontStashSharp.
- **Content**: an action's or item's Description and Summary, and an aura's Description, are `ContentField.Markup`. They
  are stored and held as strings, and what shows one calls `Parse`. Names stay plain.
  - `GameTextColorNames` lists the colour names (damage types, Positive, Negative, Emphasis and the loot box rarities).
    Core declares them (`ContentTypeDeclarations.DeclareTextColor`), and Presentation's `GameTextColors` gives each its
    colour. `ContentMarkupTests` holds the two equal and requires a name for every damage type.
  - `ContentObject` checks every Markup field as a record is read, before its codec runs, so no codec can skip it. A
    mistake, an unknown colour name included, fails the record at its line and column, whatever is escaped before it
    (`JsonStringText`). Only the record's first mistake is reported: a layer's left-out count is its number of failures.
  - The Workshop lists every mistake at its field, with its line and character in the text.
  - `ContentMarkupValidation` is the same rule for definitions made in code, through `ContentChecks`, which every build runs. A
    crafted definition with a mistake becomes a draft, not a saved record the next session can't read.
- **A stat line is one element** (`ActivatableDetailsSections.AddStatLine`): its text and its coloured suffix. It was
  the only line built from several text elements. Left alone: an ability score row, which cuts the name in its middle,
  and floating text, which draws its critical marker on the map itself.
- **Measured** (Release, a 5,000-row `ListView`): plain rows 0.34 ms a frame (0.32-0.33 before), fully formatted rows
  0.92-1.22 ms, and setting the rows 0.02-0.04 ms (42-46 ms before). The `phase-performance-testing` A/B was not run.
