# Workshop browser row symbols (2026-11-17)

A browser row shows its record's state as small coloured symbols
instead of bracketed text, and the filter menu's Show only rows and their chips show the same ones.

- **One table.** `ContentRecordMarkers.SymbolOf` is the one place a marker's glyph, colour, tooltip and filter label
  live (`ContentRecordMarker`: Unsaved ✎ dark green, Disabled 🚫, Replaced ↪, Deleted ✕ and Has errors ⚠ red, Draft 📄
  black). The row (`ContentRecordMarkers.Of`) and the Show only choices (`ContentRecordFilters.ShowOnly`: label, icon,
  tooltip) both read it. Each symbol has a sprite name, null for now, for art to replace the glyph.
- **The glyphs are Symbola's.** DroidSans has none of them; `FontService` loads Symbola-Emoji as the fallback, which has
  every one but ⊘ and ⦸ (why Disabled is 🚫). Check a new glyph against Symbola's character map before using it.
- **A marker another one says is left out of the row**: Replaced says Disabled, and Unsaved stands for Draft. The filters
  still read the state, so Show only > Draft lists an unsaved draft whose row shows only ✎, and Disabled lists the
  replaced records too. `Replaced` is a state of its own (disabled with a replacement, in `StateOf`), so its filter and
  its marker read one rule.
- **Tooltips.** Each row symbol is its own element (`RecordRow`: an `IconElement` per symbol, packed against the
  row's right end) with its own tooltip, Replaced's naming the replacement; the name says the full name, and only when
  it is cut (`Label.ShowsFullTextWhenCut`). A chip and a menu row carry the choice's tooltip -- the same text, Replaced's naming no
  record -- and a choice without one keeps "Remove filter".
- **The row** is `Builders/Browsing/RecordRow`, out of `RecordBrowserTab`: icon, the name cut with "..." to what the
  symbols leave, the symbols, greyed with a dimmed row (their colours blended toward `DimmedRowTextColor`). The pinned
  row's last symbol is a red 📌 (`BuildersPalette.PinnedMarker`), the browser's own, not a content marker; TODO's is green.
- **UIEngine pieces**: `GlyphIcon` (a glyph and colour; `Blank` keeps a column); `DropdownOption.Icon`/`TooltipText`,
  where any row with an icon makes every row keep its place; `ListFilterChoice.Icon` and its `TooltipText`, shown on the
  menu row and the chip, each as an `IconElement` child (see "Control content").
