# Terrain as content (2026-12-09)

- **Identity is the Guid.** Terrain is the `Terrain.jsonl` table, read by TerrainModule's codec and named by Guid
  everywhere: `BuiltInTerrainIds`, `TerrainChange`'s `"tr"`, an area cell's `"ter"`/`"st"`. The built-ins' Guids sort in
  their old registration order, so runtime type ids, and the seeded world, didn't move. `TerrainRegistry` is filled
  once from the content's winning records and follows redirects. Registering a Guid twice throws: a terrain's
  definition is fixed for the session.
- **One effects list.** An `OnEachTarget` entry is a contact. An `AuraSourceGrant` is an aura every cell radiates,
  untimed, at most one per aura (`TerrainContentValidation`). The contact's tags, repeat and ground-contact body part
  stay per terrain. A cell may radiate several auras (`AuraField` keeps a list per terrain type).
- **The format changed with no reader for the old one.** Core's content version went to 4 and Areas' to 2. Master and
  the ExampleMod were rewritten, and the ExampleMod adds Moss, laid by its Example room.
- **Code-held users are declared.** World generation, Admin Mode's wall commands and the Map tab's previews each list
  the terrain they lay (`TerrainUsed`; an architecture test holds Game's to its source). The Workshop shows them as
  "Code" in Used By, which refuses Delete and Cascade for those terrains.
- **The aura definitions' codec is `AurasModule`'s.** Aura registration runs only in a build declaring it.
