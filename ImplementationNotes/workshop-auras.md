# Auras as edited content (2026-12-08)

- **The Workshop checks a named aura against the held one.** `AuraContentRegistration.ProblemsOf` takes a lookup, not
  the catalog: the game passes its catalog, the Workshop `ContentWorkspace.TryResolve` (`ContentWorkspace.Checks`,
  `ContentChecks.ResolvingAurasThrough`), so an edit never reads as two definitions under one Guid. That rule still
  fires where it exists to: a definition made in code.
- **The aura catalog follows replacements**, as `Catalog<T>.Get` does: `AuraCatalog` resolves a Guid through the
  content's aura redirects before matching, so terrain and blueprints, which hold Guids in code, radiate a disabled
  aura's replacement. Delete and Cascade stay refused for what they name ("code"); Confirm With Replacement works.
  Since terrain became content, it is a content dependent of its auras (a Terrain record that "radiates it"),
  and the aura definitions' codec is `AurasModule`'s. Blueprints are what is left as code.
- **An aura's effects hold only entries placed on each target.** An aura tick applies every entry to each entity it
  reaches, so an entry placed once or per tile (`AuraSourceGrant`, `TerrainChange`: `IEffectEntry.Placement`) is
  refused at its field (`AuraContentValidation.ProblemsOf`, in `ContentChecks` and the build), and the Workshop shows
  it the moment the entry is chosen, before the record decodes (`AurasTab.TickPlacementProblemsOf` over the tree,
  `AuraContentValidation.PlacementOfEntryType`).
- **No inline aura definitions.** A Guid derived from an aura's content would make every edit a different aura, merge
  two holders' identical auras into one (the stronger winning), and leave it unable to be disabled, replaced or listed
  on its own -- and spend the 256 per variant. "New..." on a grant's Aura row gives what inline would have.
- **Adding a section scrolls it to the top** (2026-12-04): an Add on a list (its new element's heading, "[1]
  DirectDamage") or on an optional object (its heading) is scrolled to the top of the inspector's rows once they are
  rebuilt with it (`ContentInspector._pendingTopRow`, `Element.BringToTopOfView`), as far as the rows can scroll; a
  closed list opens first.
