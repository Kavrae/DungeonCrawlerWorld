# Content

The rules for records, codecs, layers and saves are in `DungeonCrawlerWorld/Game/Content/CLAUDE.md`.

- **Content**: copies fonts, the sprite sheets `Sheets.jsonl` registers (`Content.csproj` reads the table; the packs hold far more, terms in `Spritesheets/LICENSES.md`; the folder is git-ignored and local-only, so everything must build, pass its tests and draw glyphs without it) and the master manifest (`Definitions/Master/*.jsonl`, the Sprites and Sheets tables included) to output; never `Definitions/Drafts`. Not a compiled MonoGame pipeline.
