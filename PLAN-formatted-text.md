# Plan: formatted text

Let different characters in one piece of text have different formatting: bold, italic, underline, strikethrough and
colour. One string in one control, on one line or wrapped over several, and it works the same in every UIEngine
control that shows text.

**Status:** written 2026-12-01 from a read of the code, the engine comparison below and a measurement of the shipped
fonts. **Confirmed the same day**: the user answered the four open questions ("Confirmed answers") and added the bold
font. **Every phase was built on 2026-12-01.** After Phase 2, the user asked to move on to Phase 3. **Phase 2's
benchmark hasn't been run.** The user checked Phases 3 and 4 the same day. Phase 3's only problem, the "Cut short"
tooltip, was fixed and passed the Phase 4 check. Phase 4's only problem was context menu tooltips hidden behind their
menu. That is fixed (IMPLEMENTATION-NOTES "Tooltips are only to be read") and the user confirmed it. The user
checked Phases 5 and 6 too, with no problems. **The plan is complete.**

Takes over the formatting half of TODO.md "Rich text". Icons, links and animated text stay there (see "Out of scope").

## What it looks like in use

```csharp
// Markup: an authored string. Tags are read.
label.SetText(FormattedText.Parse("Deals [b]12[/b] [color=Fire]fire[/color] damage"));

// Markup with values. Tags in the literal parts are read; inserted values never are.
tooltip = FormattedText.Format($"Killed by [b]{entityName}[/b]");

// Built in code, when the colour is a value rather than a name.
line = new FormattedTextBuilder().Append(stat.DisplayText).Append(" ").Append(suffix, suffixStyle).Build();

// A plain string still works everywhere, and is always shown exactly as written.
label.SetText("[replaced by ExampleMod]");
```

## What the code says today

- **One colour per string.** `Label`, `TextWindow` (and so `TextBox` and `Tooltip`) each draw a string through
  `LabelRenderer.Draw` with one font and one colour. Anything in two colours is two elements.
  `ActivatableDetailsSections.AddStatLine` is the clearest case: it measures the stat, makes a second `TextWindow`
  after it for the "(+2)" suffix, and shows the tooltip indicator only on the second one. Neither half can wrap into
  the other.
- **Bold is already synthesized, in two places.** `Label.IsBold` and `TextWindow.Bold` both draw the whole string twice,
  a pixel apart, because `DroidSans.ttf` was the only text face until now. `Label` adds that pixel to its width. `TextWindow` adds it
  only in `TextEndPosition`, not to its wrapped width. **Centred bold labels aren't bold**: a centred `Label` returns before
  its bold copy is drawn. `ModalDialog` makes its default button's label bold, but `Button.SetText` centres it, so the
  default button doesn't stand out today. Phase 3 fixes this.
- **There is no italic face.** `FontService` holds one `FontSystem` with three fallback fonts (Latin, Japanese, symbols).
- **Text is wrapped three ways.** `StringUtility` has a hyphenating wrap and a character-count wrap for narrow boxes.
  Both return one string with the breaks inserted, so a wrapped position can't be traced back to the original text.
  `TextBox.WrapSegment` is a third, written separately because the caret and selection need that link: it keeps
  `_lineSpans` as (start, length). **Style ranges need the same link**, so the `TextBox` approach is the one to build on.
- **Cutting with "..."** (`StringUtility.TruncateWithEllipsis`) also returns only a string. It is used by `Label`,
  `ListView`, `FieldRow`, window titles and several game cells.
- **Outlines have an ordering rule.** `SpriteEffectBatch.DrawOutlinedString` draws the whole string's outline, then the
  whole string's fill, so an outline never covers a neighbouring letter. Drawing each style separately with it would
  break that where two styles meet.
- **Positions are rounded for each string.** `SpriteEffectBatch.DrawString` moves each string to a whole screen pixel
  with `MathF.Round`, which rounds halves to the nearest even number. If a line starts on a half pixel, two pieces an
  odd number of pixels apart would round in different directions and open or close a 1 px gap. A whole text block
  must be rounded once.
- **Copy uses plain text.** `TextBox.CopySelectionToClipboard` copies a slice of `OriginalText`, and `ListView` copies
  its cells. Both use `SDL_SetClipboardText`.
- **No text uses brackets as markup yet.** No name or description field found in the master tables contains `[`, `<`
  or `{`. Some code-built text does contain `[` (`ContentEditingTab`'s "[replaced by ...]").
- **JSON doesn't affect the choice of tag syntax.** `JsonWriting.Encoder` is the relaxed encoder, so `<` and `[` would
  both be readable in a `.jsonl` line.

### Font measurements (2026-12-01)

A throwaway program loaded the shipped fonts through the shipped FontStashSharp (`FNA.NET.FontStashSharp` 2.0.0):

- **Widths add up.** Seven splits chosen to show kerning and overhang ("AV|AVA", "T|o go", "Wa|ve fj", "f|j", trailing
  and leading spaces), at 12, 14, 16, 18 and 24 px: in all 35 cases, the two halves' widths added up to exactly the
  whole string's. Advances are whole pixels, and trailing spaces count. So each piece can start at the sum of the widths
  before it. A test keeps this true, because a new font could change it.
- **This FontStashSharp can synthesize bold and italic** (corrected 2026-12-01; this first said it couldn't).
  `FontSystemEffect` doesn't exist in it, and `TextStyle` offers only underline and strikethrough. But
  `FontSystem.GetFont(size, FontStyle)` uses FreeType: it slants the *outline* before drawing it (by 0.3, about 17°), and
  thickens the drawn glyph by 1 px for bold. It skips either one if the font file already has that style. This comes
  from reading its compiled code; nothing has been drawn with it yet. Phase 3 says what to check.
- **The bold font** (`Content/Fonts/droid-sans.bold.ttf`, added 2026-12-01) is Droid Sans Bold 1.00, under the Apache
  2.0 licence. In all 35 cases, its split widths add up too. Its line height matches regular's at all five sizes, but
  **at 14 px its letters sit 1 px lower**, so the baseline adjustment in Decision 9 is needed. A sample line is 4-10%
  wider than regular.
- **The bold font lacks 664 of regular's 871 characters.** It has all of Basic Latin and Latin-1. It lacks Greek,
  Cyrillic, nearly all of Latin Extended (Polish and Czech letters, for example), and symbols such as the euro and
  trademark signs. The Japanese font has none of the missing characters in the ranges checked, and Symbola has only
  some punctuation and symbols. So with bold simply put in regular's place ahead of those two fonts, bold letters in
  those scripts would have no glyph. Decision 9 puts regular next in line.
- **A colour for each glyph is available** (`DrawText` taking `Color[]`), but only within one font. It can't change to a
  bold or italic face, so it isn't enough on its own.

## How other engines do it

| | How text is formatted | Where bold and italic come from | Text that contains tags | Notes |
|---|---|---|---|---|
| **Unity** (TextMesh Pro, UI Toolkit) | Tags in the string: `<b>`, `<i>`, `<color>`, `<style>`, `<sprite>`, `<link>` and many more | A table of font assets by weight. A missing one is faked: heavier for bold, slanted for italic, with extra bold spacing | `<noparse>`, or turning rich text off. Forum answers warn that typed text can close `<noparse>` itself | `<style>` applies a named custom style. A Unity bug report covers tags left in an input field's text after deleting |
| **Godot** (`RichTextLabel`) | BBCode in the string (`[b]`, `[color=red]`), or code calls (`push_bold()`, `push_color()`, `pop()`) that skip parsing | Separate theme fonts for bold, italic and both. A missing one is synthesized; the docs say this "rarely" looks good | Replace `[` with `[lb]`. The docs say to escape typed text, not strip it | A control of its own. Overlapping tags aren't supported. `append_text` parses only the new text. `get_selected_text()` leaves out the tags |
| **Unreal** (`URichTextBlock`) | `<StyleName>text</>`; a data table maps each name to a font, size and colour | Each style row names its own font | Not covered by the pages read | A control of its own. Text names its style, never its look. Community guides say nesting isn't supported, so combinations need their own rows. Decorators add images and custom tags |
| **Bevy** (`TextSpan`) | No markup in the pages read. A text entity has child spans, each with its own `TextFont` and `TextColor` | Each span's font | Not a problem: nothing is parsed | The parent's `TextLayout` lays out every span as one block |
| **FontStashSharp** (`RichTextLayout`) | Commands in the string: `/c[red]`, `/cd`, `/f[font]`, `/tu`, `/n` | Separate fonts, through a process-wide `FontResolver` | `//` for a literal `/` | A layout class, not a control. In our package. Width and height limits, with "..." |
| **WPF** (a toolkit, not an engine) | `TextBlock.Text` for plain text, or `Inlines`: `Run`, `Span`, `Bold`, `Italic`, `Underline` | Font family, weight and style | Not a problem: nothing in the text is parsed at run time | The same control takes either form |
| **Browsers** (CSS `font-synthesis`) | Elements and styles | The font family's faces. A missing bold or slanted face may be synthesized (`font-synthesis`) | Escaped characters | The default `oblique` angle is 14° |

What we take from them:

1. **Parse once, then work with styled pieces of text.** Markup is one way to create them; code is another (Godot
   and WPF offer both). Nothing parses while drawing.
2. **One layout for the whole block.** Styled pieces share one wrap and one set of lines, as Bevy's spans do. A style
   change never causes a line break or a new element.
3. **Whether tags are read must not depend on what the text says.** Escaping typed text at every call site is easy to
   forget, and `<noparse>` doesn't make typed text safe. Bevy and WPF avoid this because text and formatting are
   separate. We can keep that safety and still have markup, by using a type.
4. **Text names a colour's meaning; a palette chooses the colour.** This is Unreal's style table and Unity's `<style>`.
   It also fits our rule that player-facing colours belong to Presentation.
5. **Real font faces look better, and synthesized ones are the fallback.** Unity, Godot and browsers all do this.
6. **Styles must nest.** Unreal's missing nesting means preparing every combination in advance. Ours combine: bold
   inside italic is bold italic.
7. **Don't make it a separate control.** Godot and Unreal add one, so adding one coloured word means replacing the
   control. This plan has to avoid exactly that, so formatting goes into the text that every control already takes.
8. **Copying without formatting is a normal default.** Godot leaves the tags out of the selected text.

**Why not `RichTextLayout`?** It's already in the package, and it does wrap and shorten text. But it treats every string
as markup, so any ordinary `/` needs escaping. Its font resolver is process-wide, which breaks our per-session and test
isolation rules. `TextBox` would need its character positions, and the documentation doesn't describe any. And our
outline order and whole-pixel rounding would still need code outside it.

## Decisions (confirmed 2026-12-01)

1. **`FormattedText` is the one text type that controls take.** It's a small immutable value: the plain text plus a
   sorted list of non-overlapping style ranges over it. The plain text never contains tags. An ordinary `string`
   converts to it automatically, with no ranges and no allocation, so most callers don't change. **A converted string is
   never parsed.** Two values are equal when their text and their styles are equal, so caches and "already showing this"
   checks notice a change of colour alone.
2. **Formatting is opt-in through three creators**, and which one is used says whether tags are read:
   - `FormattedText.Parse(markup)` reads all of it, for authored text.
   - `FormattedText.Format($"...")` uses a C# interpolated string handler. Tags in the literal parts are read, and each
     inserted value goes in as literal text. A name like "[b]Bob" shows exactly as typed, with no escaping to forget. An
     inserted `FormattedText` keeps its own formatting, on top of the formatting around it. It accepts only an
     interpolated string handler, so a ready-made `string` can't be passed by mistake.
   - `FormattedTextBuilder` is for code that already has the styles and needs no markup.
3. **The tags are BBCode**: `[b]`, `[i]`, `[u]`, `[s]` and `[color=...]`, each closed by its own name (`[/b]`).
   - Names are lower case. `[[` writes one `[`, and a `]` outside a tag is ordinary text.
   - Different tags combine. An inner colour replaces an outer one, and the outer one returns when the inner one closes.
   - BBCode is chosen over `<b>` because `<` is more common in game text ("< 50% health"), and over `/c[...]` because `/`
     is common too ("12 / 30").
4. **Mistakes show up, and never throw.** An unknown tag, a bad colour, a closing tag that doesn't match the tag open
   at that point (overlapping tags included) or an unfinished tag is shown as written. Formatting left open runs to the
   end. Each mistake is a `TextMarkupProblem` (position and message), returned by `TryParse` alongside the text. `Parse`
   shows the same text and ignores the problems, and content checks them when it loads (Decision 12).
5. **Colours are names or hex values.** `[color=Fire]` is a name, and `[color=#FF8800]` (or `#RRGGBBAA`) is a direct
   value. A name is stored as a name, and turned into a colour during layout by the `TextColorPalette` in
   `ElementServices`.
   - A colour-blind palette could later change every use at once without changing any text. Changing the palette
     changes its version, which is part of every layout's cache key.
   - Game lists the names (`GameTextColorNames`: damage types, the rarities, Positive, Negative, Emphasis), and
     Presentation gives each one a colour, reusing `LootboxChrome.RarityColor` and the comparison colours. A test fails
     if a name has no colour. This is the same split as sprite names.
   - A name with no colour uses the control's normal colour and is reported once per name on `Console.Error`.
   - Prefer names in content. Code that already has a `Color` uses the builder.
6. **Formatting changes the control's own style; it doesn't replace it.** A range with no colour uses the control's
   `TextColor`. Bold text in a bold control is simply bold. A disabled control draws every range in its disabled
   colour, so a coloured word can't make a disabled button look usable. A disabled outlined label still fades instead.
7. **One layout class handles one line and many.** `TextLayout` replaces all three wraps and the "..." cut:
   - **Input:** the text, the base style, a width and a mode: `SingleLine` (optionally cut with "..."), `WrapHyphenated`
     (read-only text) or `WrapExact` (`TextBox`, which can't show a character it doesn't hold).
   - **Output:** lines and segments. Each line has its start and length in the plain text, its width, and whether it
     ends in an added hyphen or "...". Each segment is the part of a line in one style, with its text, face and x
     position. A hyphen or "..." takes the style of the last character before it.
   - A line can break anywhere today's wrap allows, including inside a styled word. A style change is never a place to
     break: "un[b]believ[/b]able" is one word. Emoji are never split (today's surrogate-pair rule), and a `\n` inside a
     style starts a new line without ending the style.
   - **Every line is the same height**, the normal face's `LineHeight`, so row heights, caret positions and scrolling
     keep working as they do now.
   - **It maps between positions and characters** (`IndexAt(point)`, `PositionOf(index)`, and the rectangles for a
     range). `TextBox` uses these, and so will TODO "Selectable read-only text".
   - **The same code handles plain text**, as one segment per line. Nothing has a separate plain path to keep in step.
     Lines needn't break exactly where they do today, but short text must not start wrapping and no window may grow
     noticeably.
8. **Nothing is parsed, measured or laid out per frame.** Each control keeps its layout in a `KeyedCache`, keyed on the
   text, base style, width, mode and palette version. Segment strings are made once per layout. Code that draws its own
   text keeps a `TextLayoutCache`, the formatted version of `TextSizeCache`. A formatted string built every frame
   breaks the existing rule in the same way a plain one does.
9. **Four styles: real where we have the font, synthesized where we don't.** `FontService` takes a `FontFamilyFiles`
   value (regular, plus optional bold, italic and bold italic, and the fallback fonts). The game and the Workshop supply
   their own. **Ours are `DroidSans.ttf` and `droid-sans.bold.ttf`: bold is real, italic is regular slanted, and bold
   italic is bold slanted.** `GetFace(size, emphasis)` returns a `TextFace`: the font, its measurer, its baseline, and whether bold or italic
   is synthesized.
   - **Each face falls back to the regular face first**, then to the shared fallback fonts: bold, regular, Japanese,
     Symbola. A character the bold font lacks is drawn at normal weight instead of disappearing, so a word can mix
     weights (a Polish name with one thin letter). A fuller bold font would fix that, and only the file would change.
   - **Synthesized bold** (for a family with no bold font, so not ours) is today's second copy 1 px to the right. The 1 px is now counted once per segment, in the
     layout, so controls no longer add it themselves. Text made bold with `IsBold` or `TextWindow.Bold` gets the real
     font in the game and the Workshop, so it becomes a little wider.
   - **Synthesized italic** slants each glyph's four corners around the baseline, starting at 14°, with the final angle
     chosen by eye. The slant goes in a separate draw argument, not in `SpriteDrawStyle`, which describes shading only.
   - The slant doesn't add to the text's width. A line that ends in slanted text reports the overhang separately, and
     controls include it in their drawn size so the last letter isn't clipped.
   - Fallback glyphs (Japanese, emoji) keep their own weight in a real bold face. Synthesized italic slants them like
     any other glyph.
   - **All faces share the regular face's baseline.** Each baseline is measured once per font from the bottom of "H", and
     the difference is added when drawing, because a bold font can have different metrics.
10. **One renderer draws every layout.** `TextLayoutRenderer` is static and holds nothing. It works with any
    `ISpriteDrawTarget`, like the other helpers:
    - It **rounds once for the whole block**, through a new `ISpriteDrawTarget.SnapToWholePixel`. Segments then sit at
      whole-pixel distances from there.
    - For outlined text, **all outlines are drawn before any fills**. Outlines already exist as
      `SpriteDrawStyle.OutlineOnly`, so this needs two passes over the segments and no new draw method. Extra bold
      copies follow the same order.
    - Underline and strikethrough use `FillRectangle`, placed from the baseline, in the text's colour. A line continues
      unbroken across neighbouring segments that have the same decoration and colour. On outlined text, they get a
      black edge drawn with the outlines. FontStashSharp's own underline isn't used: its rectangle would reach the
      outline pass as if it were a glyph.
    - The shader doesn't change, so no `.fxb` needs rebuilding.
11. **Every UIEngine control takes `FormattedText` wherever it shows words:**
    - **Text and labels:** `TextOptions.Text`, `Label`, `TextWindow`, `TextBox`, `TextDivider`, `Button.SetText`,
      `Toggle.SetLabel`, `ToggleList`, window titles, tab titles, `Folder` and `GridControl`.
    - **Popups:** `Tooltip` (body, title and every `TooltipRow` column), `TooltipText` wherever it appears
      (`Element`, `DropdownOption`, filter choices), `CursorTextContent` and `ModalDialog`.
    - **Lists and fields:** `DropdownOption` labels, `DropdownField`, `ListView` headers and cells, `ListEditor`,
      `FieldRow`, `FieldSectionHeader`, and the filter button and chips.
    - **Still plain:** single-glyph icons, sprite names, key labels, masks, numeric input, and numbers that Presentation
      draws itself on icons and bars (`LabelRenderer` keeps its `string` overloads for these).
    - Searching, sorting, filtering and copying use `.Text`, so a tag never affects a match. Control-specific overrides
      still apply: a menu row's highlight stays behind its text.
    - A test checks the public members of UIEngine's controls and option records, and fails for any `string` that is
      shown as words and isn't on a short list with a reason for each entry. A new control can't quietly go back to
      plain text.
12. **Content descriptions can use markup.** The Description and Summary of actions and items, and the Description of
    auras, become `ContentField.Markup(...)`, a new field kind that is still stored as a string.
    - The codec's output doesn't change, so no existing file changes.
    - The game gives its colour names to the build's `ContentTypeRegistry`, as it does its tags, so Engine can check
      them without knowing what they are.
    - Reading reports each markup problem, including an unknown colour name, at its file, line and column. Like any bad
      field, that fails the record in master and mods, and leaves it out of a save or Drafts.
    - Definitions still hold the authored `string`, and the views that show it call `FormattedText.Parse`. Names stay
      plain: they are sorted, searched and put inside other sentences.
    - Mods can use any listed name or a hex colour. Letting mods add their own names can wait until one needs it.
13. **`TextBox` can show and keep formatting, but in this plan the user can't add it.** Typed and pasted text stays literal.
    `SetText` takes `FormattedText`, so any text box, editable or not, can show formatted text.
    - **Editing keeps the styles around the edit.** Text added inside a style takes that style. Text added where two
      styles meet takes the style before it, and text added at the very start has none. Deleting text shortens its
      style, and undo restores both.
    - `OriginalText` becomes `.Text` of the value the box holds, so code reading typed text still gets plain text.
    - A masked box ignores formatting. Ghost text can be formatted, in the ghost colour by default.
    - Formatting buttons and hotkeys (Ctrl+B) are a later, opt-in feature: TODO.md "Rich text", "User-entered
      formatting". Typing tags never creates formatting, even then. Workshop description fields show
      the tags themselves, because the tags are what's being edited; the preview shows the result.
14. **Copy stays plain text.** Ctrl+C and Copy put `.Text` of the selection on the clipboard, without added hyphens or
    line breaks, and Ctrl+X does the same. Copying the formatting too is TODO.md "Copy With Formatting" (Engine, Low
    Priority). The only thing this plan leaves ready for it is `FormattedText.Slice`, which keeps the styles of the part
    it returns.

## Shape of the code

| Layer | New | Job |
|---|---|---|
| Engine (`Engine.Text`) | `FormattedText`, `TextStyleRange`, `TextEmphasis`, `TextColorReference` (none, a name, or packed RGBA, because Engine has no `Color`) | The value |
| Engine | `FormattedTextBuilder`, the `Format` handler, `TextMarkupParser`, `TextMarkupProblem` | Creating it |
| Engine | `TextLayout`, `TextLayoutLine`, `TextLayoutSegment`, `TextLayoutMode`, and a measurer that takes the emphasis | Layout. It needs no font library, so it can be tested without one |
| Engine (`Engine.Content`) | `ContentField.Markup`, `ContentFieldKind.Markup` | Content |
| UIEngine | `FontFamilyFiles`, `TextFace`, `TextColorPalette`, `TextLayoutCache`, `TextLayoutRenderer` | Faces, colours and drawing |
| Game | `GameTextColorNames` | The colour names |
| Presentation | The game's `TextColorPalette` | The colours |

**Deleted at the end:** `DisplayText`, `FormatTextCriteria`, `FormatTextMode`, `StringUtility` (its wrapping, cutting and
line-measuring methods, then `BuildPercentageBar`, which nothing used any more), `TextBox`'s wrap and `_lineSpans`, and
the bold code in `Label` and `TextWindow`. There's no compatibility layer; callers are changed.

A namespace hides anything else with its name, so `Engine.Text` was checked: no Engine type or namespace is called
`Text`, and no code in the solution uses a partly qualified `Text.Json` or `Text.StringBuilder`, which it would break
inside `Engine.*`.

## Phases

Each phase ends with a check before the next begins: in game, in the Workshop, or both.

### Phase 1: the value and the markup (Engine) (built 2026-12-01)
Settled while building it:
- **A `string?` doesn't convert.** C# would turn a null `string?` into an *empty* `FormattedText?`, so "no tooltip" would
  become an empty tooltip. The conversion takes a non-null `string`, so the nullable warning fails the build instead.
  (Replaced in Phase 4: a second conversion keeps null as no text.)
- **A tag must be whole within one literal part of a `Format` string.** `$"[color={name}]"` shows as written, so a value
  can never become part of a tag. Use the builder for a colour that is a value.
- **`Format` can't lose a value's formatting unnoticed.** Formats (`{amount:N0}`) need an `IFormattable` value, and
  alignment (`{name,10}`) isn't offered, so neither compiles with a `FormattedText`. `FormattedText?` has its own overload.
- **An unfinished tag shows only its `[` as written**, and reading continues right after it, so a correct tag later in
  the text still works. A tag left open is reported where it opened, and problems are listed in text order.
- **The edit for `TextBox` is `ReplaceText(start, length, insertedText)`.** Replacing a selection works like deleting it
  and then typing, so typing over a whole bold word takes the style before that word.
- **`TextStyle`** (an emphasis and a colour) is the style of a range. `Within(surroundingStyle)` is the one rule for
  nesting, used by tags, inserted values and the builder.
- **A packed colour isn't premultiplied by its alpha**, so Phase 3 must convert it for drawing.

`FormattedText`, the builder, `Parse`, `TryParse`, `Format`, `Slice`, and replacing part of the text (for `TextBox`).
Nothing is drawn yet.

Tests:
- Nested, repeated and empty tags, and neighbouring ranges of the same style joining into one.
- `[[`, a lone `]`, and every mistake in Decision 4: the text shown and the problem's position.
- `Format` inserts "[b]", "[[" and "[/b]" exactly as they are. An inserted `FormattedText` keeps its formatting, and a
  tag opened in one literal part and closed in a later one covers the value between them.
- Two values that differ only in colour aren't equal, and their hash codes agree with their equality.
- Converting a plain string allocates nothing.
- Replacing text before, inside, across and at the edges of a range, with `Slice` giving the matching styles.

*Check:* the tests only; nothing changes on screen.

### Phase 2: layout, plain text first (built 2026-12-01; benchmark to do)
Settled while building it:
- **One wrap for both modes.** A word that fits nowhere else is broken between characters, without a hyphen when there is
  no room for one. Boxes narrower than about six characters used to be cut every few characters, even mid-word. Now
  they break at spaces first, and a line break in the text always starts a new line.
- **The space at a line break is on neither line.** Read-only text used to keep it at the end of the line, which made
  some windows a few pixels wider. Text that exactly fills its width now fits. Leading spaces are always kept; the old
  read-only wrap dropped them, so `NotificationCenter` no longer puts spaces around its blank lines.
- **Where two lines meet, the index is on the first one**, as before. A space typed at the end of a full line stays there.
- **Rounding is still done in two steps, once for the whole block:** the local position, then the screen position. With
  one step, text centred on a half pixel would move 1 px in some windows. A test compares it with `LabelRenderer`.
- **Layout never measures half of a whole emoji.** `TextMeasurement` moves such an index to the start of the emoji.
  FontStashSharp throws on text that ends in the first half of one, so "..." cuts and text box scrolling could have
  crashed.
- **Segments are made the first time they're drawn**, so a layout that is only measured costs little.
- **`ListView` lays out a row's cells when it first draws that row**, not every row's as soon as they're set.
- **`TextWindow.TextLayout` replaces `DisplayText`**, and `UpdateTextLayout` replaces `ReformatDisplayText`. Whitespace-only
  text uses `TextLayout.Blank`, with no lines, so it takes the same room as before.
- **`ITextMeasurer` takes the emphasis**, but `FontStashTextMeasurer` ignores it until Phase 3 adds the other faces.
- **Synthesized bold's extra pixel must keep widths adding up**, because layout adds the widths of words and spaces.
  Phase 3 does this with a pixel after every glyph.

**The baseline** is the Phase 1 Release build, copied by hand to
`Log/phase-benchmarks/baseline-build-release-formatted-text-phase1` (for `-BaselineName formatted-text-phase1`). The
benchmark script didn't run because Windows blocks PowerShell scripts here, so running it needs the user's approval. Its
`-Compare` is headless and draws no text, so it can't measure this change. That needs windowed runs of both builds, with
the same windows opened by hand.

Add `TextLayout` and move every wrap and "..." cut onto it, still showing plain text only, so any difference on screen
comes from layout alone. `TextWindow`, `TextBox`, `Label` and every other cut caller change. Add `TextLayoutRenderer`
with its single rounding and its outline order.

Tests (with the fixed and variable width measurers that `StringUtilityTests` uses, moved to the new class):
- The existing wrapping and cutting cases, still guarding against the same bugs: long words, very narrow and negative
  widths, emoji, embedded and trailing newlines, and text that can't fit.
- Every character belongs to exactly one line or is a separator dropped at a line break, for random text and widths.
- `IndexAt` and `PositionOf` agree on every line, and the `TextBox` caret, selection and Page Up/Down tests still pass.
- With the real fonts, split widths add up exactly (the measurements above).
- Segments placed from a half-pixel start keep whole-pixel gaps, and every outline is drawn before the first fill.

*Check, in game and the Workshop:*
1. Item Details, the Health window, notifications and tooltips wrap sensibly, and nothing is clipped or noticeably larger.
2. In the Workshop, edit a long description. Click, drag, double-click, triple-click, Home/End, Up/Down and Page
   Up/Down put the caret and selection on the right characters.
3. Narrow a Workshop browser. Names are cut with "...", and hovering a cut name shows it in full.
4. Map glyphs, hotbar numbers and floating damage look the same as before.

Then run a windowed benchmark against Phase 1 with the inventory, Item Details and a notification open, through the
`phase-performance-testing` skill.

### Phase 3: faces, colours and decorations (built and checked 2026-12-01; tooltip fix to check)
Settled while building it (where this differs from the decisions above, this is what was built):
- **FontStashSharp's own slant was tried and not used.** It's the smoothest, cuts nothing off and leaves upright text
  alone, but it slants each glyph and then places it as if it were upright. Letters whose left edge is high up (W, T, 1)
  land several pixels too far left, so "Hgjy Wolf 12" reads "HgjyWolf 1 2", and it doesn't expose what is needed to
  correct that. Decision 9's slant has the right spacing, but slightly stepped edges. Smoothing it blurred small text
  and would need a shader change. **The user accepted its look on 2026-12-01**, so slanted font files aren't needed.
- **The slant is exactly 0.25 (about 14.04 degrees)**, so no pixel reads exactly between two texels. A tie like that
  could make moving text shimmer. Drawn with the real shader at 5,418 places for each of three sizes, outlined and not,
  it looked the same every time.
- **The baseline depends on each segment's first character.** FontStashSharp places a whole string by the font its first
  character comes from, so a bold segment starting with "Ж" (from the regular font) sits differently from one starting
  with "H". `TextFace.BaselineYOf` measures it once per first character. Text that starts with a fallback character now
  shares its line's baseline too.
- **Synthesized bold adds a pixel after every glyph, not once per segment**, through FontStashSharp's character spacing.
  Two parts still measure as wide as both together, which settles Phase 2's note. Our fonts don't use it.
- **A line's overhang counts towards whether it fits** (`TextLayoutLine.Overhang`, `TextLayout.DrawnWidth`) but not
  towards its width. A space draws nothing, so it has none.
- **Named colours are found when text is drawn**, not during layout, so a palette has no version and no layout depends on
  it. A `#RRGGBBAA` colour is converted to the premultiplied form drawing uses.
- **`FontFamilyFiles.FaceFor` decides which file a face uses** and what is synthesized, with no fonts loaded.
  `GameFontFamily` (Presentation) holds the game's files. `TestFonts` repeats them, and a test keeps the two the same.
- **`GlyphSynthesis`** (slant, baseline and spacing) is the separate draw argument. Elements draw through
  `Element.DrawTextLayout`, which supplies the batch and palette.
- **`TextStyle` clashes with FontStashSharp's own**, so files that use both start with
  `using TextStyle = Engine.Text.TextStyle;`.
- **A dialog's default button** is now bold and centred, and its width is measured in bold.
- **`TextOptions.Text` and `Button.SetText` take `FormattedText` too.** `Label.Text` and `TextWindow.OriginalText` are
  still the plain characters, beside `FormattedText`.
- **Found in the check: "Cut short" had no tooltip**, a bug from before this plan. `Label.ShowsFullTextWhenCut` only took
  effect at the next layout, so turning it on after a label was added did nothing until then. A tall tab hid this: its
  scrollbar appeared after the label was added and laid everything out again. The option now takes effect at once, and
  the gallery test runs at three tab heights.
- **Licence:** `Content/Fonts/droid-sans-license.txt` has each Droid font's own copyright line (2007 for regular and bold,
  2009 for Japanese) and the Apache 2.0 terms, and is copied to the output.

**Start by trying FontStashSharp's own slant** (see "Font measurements"), before building Decision 9's. Slanting the
outline should look smoother than moving the pixels of a finished glyph, and would need no changes to the batch. Its code
sizes a glyph before slanting it, so check:
- whether the ends of slanted letters are cut off ("f", "T", "l" and "d" are the likeliest);
- whether upright glyphs in the same font are still measured correctly after a slanted one is drawn;
- how its fixed angle looks at 12, 14 and 18 px, and whether it also slants fallback glyphs.

If any of these can't be fixed, use Decision 9's slant. Either way, bold comes from the real bold font.

Add the Apache 2.0 licence text and Droid Sans's copyright notice beside the fonts (`license.txt` covers only Pixel
Perfect), and copy them to the output. Then add `FontFamilyFiles`, `TextFace`, both synthesized styles, the baseline alignment, the palette, underline and
strikethrough. `Label` and `TextWindow` take `FormattedText`, and their bold becomes a base style. The **Control Gallery**
tab gets a formatted text section: every style and combination on one line, the same text wrapped, and outlined,
disabled, centred and cut with "...".

Tests:
- Each combination uses its real face, or the right synthesized style when that face is missing. With our fonts, bold
  is real and both italics are slanted.
- A bold character that only the regular font has (a Cyrillic letter) uses the regular font's glyph and width.
- Faces with different baselines line up, and a bold segment is 1 px wider, only when synthesized.
- A slanted glyph's bottom corners stay at the baseline and its top corners move right. Its outline copy moves the same
  way, and the clip check uses the slanted corners.
- Disabled text draws every range in the disabled colour.
- A label grows to fit slanted overhang. The last glyph isn't clipped.

*Check, in the Control Gallery:*
1. Bold, italic, bold italic, underline, strikethrough and colours all show inside one line. Letters of different
   styles share a baseline.
2. Narrowing the panel wraps the text mid-style without losing the style or overlapping letters.
3. **Is synthesized italic readable at 12, 14 and 18 px?** The atlas uses point sampling, so slanting moves whole rows
   of pixels and may look jagged. If it does, stop before Phase 4: try a smaller angle first, then a slanted font file
   (see "Confirmed answers").
4. In outlined text, no outline covers the neighbouring letter where the style changes.
5. A dialog's default button (quit the Workshop with unsaved changes) now has a bold label, and it stays centred.
6. Moving the window with the text in it opens no gaps between styles.
7. At 14 px, bold and normal letters in one word sit on the same line.
8. Bold Cyrillic, Greek and Polish sample text shows every letter, even where a letter is normal weight.
9. Existing bold text (menu headings, default buttons) still fits, since real bold is wider.

### Phase 4: every control (built 2026-12-01)
Change the rest of Decision 11's controls and add the test that checks them. Add a formatted example of each to the
Control Gallery. `ListView` and tooltip rows still draw their own rows, with one `TextLayoutCache` for each visible
cell, not one for each row in the list.

**As built:**
- **Null stays null.** `FormattedText` has a second conversion, from `string?` to `FormattedText?`, so
  `isCut ? text : null` and passing on a `string?` compile unchanged. A `string?` given where text is required still
  warns. This replaces Phase 1's "A `string?` doesn't convert". One case needs care: where a `FormattedText` and `null`
  meet (`condition ? text : null`, a `switch`, or `text ?? maybeString`), null would become the empty text. Each of
  these gives a nullable warning, which is a build error here; write `default(FormattedText?)` instead.
- `FormattedText.Join` joins texts and keeps their styles. `FontStashTextMeasurer.MeasureLineWidth` measures one line.
- `ControlsTakeFormattedTextArchitectureTests` searches every public member of UIEngine's UI types, including inside
  lists, tuples and delegates, and lists every plain string with a reason. `TextBox.GhostText` can be formatted.
- The gallery's "Formatted controls" group is in `ControlGalleryTab.FormattedControls.cs`, and a markup mistake there
  fails its tests. `WorkshopTabContext` now holds the shell's `PointerState`, for the cursor text.
- **Different from above:** `ListView` keeps a row's layouts once it has been drawn, until the rows or widths change,
  instead of one `TextLayoutCache` for each visible cell. Scrolling back to a row lays nothing out again.

**Benchmark** (a 5,000-row list scrolling 45 px a frame through the real batch and shader; Release; three runs of each
build, alternated with a Phase 1 build). It measures drawing on the CPU, not the whole game:

| | Phase 1 | Phase 4, plain | Phase 4, every cell formatted |
|---|---|---|---|
| Median frame, first scroll | 0.32-0.33 ms | 0.34 ms | 0.92-0.95 ms |
| Median frame, second scroll | 0.38-0.39 ms | 0.38-0.39 ms | 1.02-1.22 ms |
| Setting the rows | 42-46 ms | 0.02 ms | 0.02-0.04 ms |
| Allocated per frame, first / second scroll | 40 / 40 B | 3.8 KB / 40 B | 6.6 KB / 40 B |

Plain rows cost up to about 0.03 ms more a frame the first time they are scrolled to, and the same after that. Phase 1
cut every cell when the rows were set; each row is now laid out when it is first drawn.

*Check, in the Control Gallery:*
1. Every control in Decision 11 shows bold, italic and coloured words: a button, toggle, dropdown row, list cell and
   header, field label, tooltip body, title and row, dialog, window title, tab, divider, chip and cursor text.
2. Searching a list for a word that is partly bold finds it, and sorting ignores formatting.
3. A list of thousands scrolls as smoothly as before. Benchmark it.

### Phase 5: text boxes (built 2026-12-01)
`TextBox` holds `FormattedText`, with Decision 13's rules for editing, undo and paste, and Decision 14's for copying.

**Also fix editing emoji, a bug from before this plan.** Arrow keys, Backspace and Delete move or delete one `char`,
which is half an emoji. Backspace can leave the first half at the end of the text, and FontStashSharp throws when it
measures that (checked 2026-12-01). Check whether typing an emoji, which may arrive one half at a time, has the same
problem. Arrow keys, Backspace, Delete, pasting up to the maximum length and typing must all treat an emoji as one
character.

Tests drive the real `UiInputController`: type at the start, inside, at the end of and between styles; delete across
them; undo and redo; paste text that contains tags; copy a selection that crosses styles and a wrapped line; and use a
masked box.

**As built:**
- **Typing an emoji crashed before this phase.** FNA raises each `char` of it on its own, in one frame (checked by
  pushing real SDL text events), and the box measured the text after each. Measuring the first half throws.
  `UiInputController` now passes on each frame's typed text as one string with no half of a surrogate pair. A first half
  at the end waits for the next frame; any other half is dropped. `HandleTextInput` and `OnTextInputAction` take that
  string.
- **A character is what a reader sees as one** (`TextCharacters`: Unicode grapheme clusters, from .NET's `StringInfo`).
  Keeping surrogate pairs together isn't enough: a heart, a skin tone, a flag, a family or a letter with a combining
  accent is several code points. The caret and the ends of a selection are never inside one, nor is an index found from
  a point, the end of a wrapped line or the start of what a long single line shows. `MaximumLength` counts characters
  too. The fonts still draw each code point's own symbol, so a family shows as three people.
- **Every insertion is one path, `TextBox.InsertText`** (typing, paste and Shift+Enter), over `FormattedText.ReplaceText`.
  Replacing a selection raises `TextChanged` once, not twice. A change of formatting alone can be undone but doesn't
  raise `TextChanged`.
- **The clipboard can be replaced** (`ReadClipboard`, `WriteClipboard`, `HasClipboardText`), so tests never touch the
  user's.
- A chosen `SearchableChoiceField` choice shows its formatting. Its value, and any free text, are the characters alone.
- A masked box still shows one mask character per `char`, so an emoji shows several. They are moved over and deleted
  together.
- Tests: `FormattedTextBoxTests` (with 2,400 random edits, each checked for a split character, then undone),
  `TextCharactersTests` and `TextLayoutTests`.

*Check, in the Control Gallery:*
1. In a formatted text box, typing inside a bold word makes bold text, and undo brings back both text and style.
2. Copying a formatted selection into Notepad gives plain text, with no tags and no added line breaks or hyphens.
3. Typing or pasting `[b]hi[/b]` shows exactly those characters.

### Phase 6: the game and content (built and checked 2026-12-01)
- `GameTextColorNames`, Presentation's palette, and `ContentField.Markup` on Decision 12's fields, with the Workshop's
  errors and previews. `TryParse` accepts any valid colour name and doesn't say where each one is, so it needs to be
  given the known names before it can report an unknown one at its position.
- **`AddStatLine` becomes one element.** A stat and its suffix are one `FormattedText` with one tooltip, and
  `StatLineWidth` measures that one layout. This shows the feature doing what it's for.
- Check the other lines built from several elements (the Health window, the inspector, notifications, loot box results)
  and change the ones where it simplifies the code. Text in separate columns stays separate.
- Use markup in one or two descriptions, as examples. Rewriting the others is content work, not part of this plan.

Tests: each markup mistake in a record is reported at the right line and column (including after escaped characters);
a correct record is written back byte for byte; every colour name has a colour; a player or item name containing tags
shows as written in each changed line.

**As built:**
- **Core declares the colour names** beside its codecs (`ContentTypeDeclarations.DeclareTextColor`), so every build has
  them, a test's few modules included. An unknown name is a mistake, but its tag is still read, so its closing tag isn't
  a second one.
- **Markup is checked before the codec runs**, in the loop over the schema's fields, so no codec can skip it. The codecs
  still read and write a string.
- **Reading a file reports a record's first mistake and says how many more the text has**, rather than each one (changed
  from Decision 12). The startup summary counts failures as left-out records, so several for one record would be counted
  wrongly. The Workshop lists every mistake, with its line and character in the text, because a record being edited has
  no file column.
- **Definitions made in code follow the same rule** (`ContentMarkupValidation`, in every build and in `ContentChecks`).
  Without it, a crafted definition with a mistake would be saved and then left out of the next session.
- **Names in generated descriptions are escaped** (`FormattedText.EscapeMarkup`: a tome's spell, a loot box's type).
- **The stat line was the only line built from several text elements.** An ability score row cuts the name in its
  middle, which a layout can't do. Floating text draws its critical marker on the map itself.
- **Examples:** the Toxic Flask's summary, Fireball's description (and so its tome's), and the rarity in a loot box's.
- **The A/B against the Phase 2 build hasn't been run,** for the same reason as Phase 2's.

*Check, in game and the Workshop:*
1. In Item Details, Action Details and comparison, changes and differences have the same colours as before. Each line
   has one tooltip, and its indicator is after the suffix.
2. In the Workshop, put `[color=Fire]fire[/color]` in an item's description. The preview colours the word, and after
   Publish and Play, so does the game.
3. Put `[color=Fier]` in the description. The Error List names the field and column, and Publish refuses the record.

Then run the `phase-performance-testing` A/B against the Phase 2 build.

### After the last phase
Write IMPLEMENTATION-NOTES "Formatted text" and update the UIEngine, Content and Presentation parts of CLAUDE.md.
Reduce TODO.md "Rich text" to what's left, including "User-entered formatting". Update "Selectable read-only text", which then needs only the input half,
because the layout already maps positions to characters.

## Risks

- **Phase 2 touches all text.** That's why it's separate and shows only plain text. Any difference on screen comes from
  layout, and the tests written for today's bugs move with it.
- **Synthesized italic may look bad** at small sizes. Phase 3 checks it before any other control depends on it. Using a
  slanted font file instead changes only `FontFamilyFiles`, not the layout or the markup.
- **The bold font has few characters**, so bold text in some languages mixes weights (Decision 9). Today's synthesized
  bold thickens every character, so for those characters this is a step back. English isn't affected. Find a fuller
  Droid Sans Bold before Localization needs one.
- **More draw calls.** Faces are separate `FontSystem`s, so each has its own atlas texture, and each change of face in a
  line starts a new draw call. Underlines switch to the white texture too. This affects only formatted text, and a few
  extra calls should cost little, but Phases 3 and 4 measure it. If it matters, put the faces in one shared atlas
  (`FontSystem.SetFontAtlas`), after checking that they can share one.
- **More work per layout.** Plain lines become separate strings. Layout runs only when its key changes, but check
  text that changes often (status text, diagnostics) for allocations.
- **Automatic conversion can hide a missed caller.** Passing a markup `string` to a control shows its tags. That's
  deliberate: the mistake is visible, and typed text is never read as markup by accident.

## Out of scope

- **Still in TODO "Rich text":** user-entered formatting (buttons and hotkeys, opt-in for each text box), more work on
  reporting content mistakes, inline icons, links, and animated effects (shake, wave, typewriter).
- **Font size inside a line.** It would make line heights vary, which caret positions, row heights and scrolling all
  rely on not happening. A segment already has its own face, so only line heights would need to change.
- **Background highlights, alignment tags, lists, tables and superscript.** Nothing needs these, and layout elements
  already handle columns.
- **Copying or pasting formatting:** TODO "Copy With Formatting".
- **Localization.** Markup stays inside the translated string, so a translator can move a coloured word. A translated
  template must be read **before** its values are inserted, as `Format` does, so a player's name can't add tags.
- **SDF glyphs** (TODO "Replace the text outline with SDF glyphs and an outline shader"). It changes how each glyph is
  drawn, below everything here. An SDF shader could also draw smoother synthesized bold and italic.

## Confirmed answers

Answered by the user on 2026-12-01:

1. **Plain strings are never parsed (Decisions 1 and 2).** Markup needs `Parse` or `Format`, so names and typed text are
   safe everywhere. Formatting added by the user will be a separate, opt-in setting for each text box (TODO "Rich text",
   "User-entered formatting").
2. **Fonts (Decision 9): Droid Sans Bold for bold, slanting for italic.** Droid Sans has no matching italic, and all text
   stays in Droid Sans. If slanting looks bad in Phase 3, the options are a smaller angle, or a slanted font file made
   once from each Droid Sans font. A font file is still slanting, but smoother than slanting the finished pixels. Before
   making one, check the licence's terms for changed files and the font's name.
3. **A content markup mistake fails the record (Decision 12)**, like any other content mistake. TODO "Rich text"
   explores this further.
4. **Formatted text boxes keep their styles while being edited (Decision 13).**

## Sources

Read for the comparison on 2026-12-01. A table cell says when a page didn't cover something. The notes on typed text
closing `<noparse>` and on Unreal's nesting come from search summaries of community posts, not from official pages.

- Unity: [TextMesh Pro tags](https://docs.unity3d.com/Packages/com.unity.textmeshpro@3.2/manual/RichTextSupportedTags.html),
  [font asset weights and faked styles](https://docs.unity3d.com/Packages/com.unity.textmeshpro@3.2/manual/FontAssetsProperties.html),
  [`<noparse>`](https://docs.unity3d.com/Packages/com.unity.textmeshpro@3.2/manual/RichTextNoParse.html),
  [a forum thread on typed tags](https://forum.unity.com/threads/prevent-textmeshpro-tags-from-being-written-in-game.972894/),
  [the input field bug report](https://issuetracker.unity.com/issues/3140/tags-are-left-in-the-text-property-when-deleting-tmp-input-field-text),
  [UI Toolkit tags](https://docs.unity3d.com/Manual/UIE-supported-tags.html)
- Godot: [BBCode in RichTextLabel](https://docs.godotengine.org/en/stable/tutorials/ui/bbcode_in_richtextlabel.html),
  [RichTextLabel](https://docs.godotengine.org/en/stable/classes/class_richtextlabel.html),
  [FontVariation](https://docs.godotengine.org/en/stable/classes/class_fontvariation.html)
- Unreal: [UMG Rich Text Blocks](https://dev.epicgames.com/documentation/en-us/unreal-engine/umg-rich-text-blocks-in-unreal-engine),
  [Epic's blog on decorators and parsers](https://www.unrealengine.com/en-US/tech-blog/advanced-text-styling-with-rich-text-block),
  [a forum request for nested styles](https://forums.unrealengine.com/t/rich-text-style-inheritance/1846970)
- Bevy: [TextSpan](https://docs.rs/bevy/latest/bevy/text/struct.TextSpan.html),
  [TextLayout](https://docs.rs/bevy/latest/bevy/text/struct.TextLayout.html)
- FontStashSharp: [rich text](https://fontstashsharp.github.io/FontStashSharp/docs/rich-text.html) (the original
  project's page; the API in our package was checked directly)
- WPF: [TextBlock overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/textblock-overview)
- CSS: [font-synthesis](https://developer.mozilla.org/en-US/docs/Web/CSS/font-synthesis),
  [font-style](https://developer.mozilla.org/en-US/docs/Web/CSS/font-style)
- Fonts: [Droid Sans](https://www.fontsquirrel.com/fonts/droid-sans), [Open Sans](https://wikipedia.com/wiki/Open_Sans)
