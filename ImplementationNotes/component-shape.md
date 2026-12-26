# Component shape (2026-11-03)

- **Shape doesn't cost; choose it for what it allows.** Field, auto-property and `record struct` writes through a `ref`
  compile to identical Tier1 machine code (see "Component writes: write scopes and struct updaters").
- **Mutable components use auto-properties**, which the interfaces they implement (`IScheduledTimer`,
  `IRelationshipLink`, `IHotkeySlotBinding`) need anyway. A public field only where a member must be passed by `ref` or
  a nested struct changed in place; no component has one today.
- **`readonly` struct or record only for a component never changed after it is added** (markers, snapshots, spawn
  records). Replacing a whole struct (`with` plus a set) costs about 25% more per write than changing it in place, so a
  component written on a hot path is mutable: `DamageContributionComponent` went from a `readonly record struct`
  rewritten with `with` on every hit to a struct whose `TotalDamageDealt` the ledger adds to in place.
  `ProcessingTierComponent` (on a tier change) and `SpawnRecordComponent` (its crawler flag, once) are rewritten whole,
  and stay readonly: both are a few bytes, so a whole write costs what an in-place one does.
- **Any non-auto member of a mutable component is `readonly`**, so reading it through `ref readonly` (every
  `GetReadonly`) never copies the struct. Auto-property getters are readonly already.
- **The other conventions this pass settled:** a `*State` class is a bag of public fields for one or two collaborators
  (`ElementGeometryState`'s doc comment, with `PointerState`'s single-writer exception), and UIEngine's options bags
  (`ElementOptions` and its parts) are `init`-only.
- **Every component is described** (2026-11-18, "Component property tables"): `[DescribedComponent]` on a
  `partial` struct. A get-only member that names the instance (a Multi pool's timer or instance key, what the pool holds
  one of per entity) stays `{ get; }`; any other value a constructor sets is `{ get; init; }`, so a table can write it
  through `with`. A settable member something else is indexed by or rebuilt from (a keyed timer's key, an aura source,
  `TransformComponent`, the tier, the spawn record) is `[ReadOnlyProperty]`. Private state is read by a described
  property or marked `[NotAProperty]` (a timer wheel's mark needs neither).
