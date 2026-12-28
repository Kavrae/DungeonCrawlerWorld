# Gameplay tags

Replaced the flat `Tag` enum (the plan, now deleted, landed in four phases on 2026-09-30).

- **Engine (`Engine/Tags/`):** `GameplayTag` is a 2-byte handle to a dot-separated name; the parent is
  the name minus its last segment. `GameplayTagNames` is the process-wide intern table (names and
  parents only -- which tags a build accepts is its `GameplayTagRegistry`). **Ids follow intern order,
  which follows static-initialization order, so they differ between runs: never order, save or persist
  by id.** Sort by name; save by name.
- **`GameplayTagSet`** wraps one immutable `ushort[]` (8 B), keeps the order tags were given (never id
  order), de-duplicates, and has no size cap. Build sets once (a definition, a static field), never per
  frame; queries allocate nothing. `Has` is parent-aware, `HasExact` isn't. `GameplayTagQuery` (all /
  any / none) is a shared immutable instance on definitions and shared data, never a per-entity value.
- **Registration:** `IModule.DeclareTags`, run by `GameBuildPass.BuildModules` before
  `RegisterComponents`; declaring a tag declares its parents. The built-in vocabulary is
  `Game/Tags/GameTags.cs`, declared by `CoreModule` so a tag shared between modules never forces a
  `Requires`. `ContentTagValidation` (one of `ContentChecks`' rules, run after Configure beside `ResolveAll`) throws on an action or item
  -- or one of its `StatModifierGrant` conditions -- using an undeclared tag, so a mod with a typo fails
  its dry run (`UndeclaredTagItemModule` fixture).
- **Combine, don't nest:** a tag has a parent only if every child always is that parent
  (`Delivery.Melee.Unarmed`). A property that applies to unrelated things is top-level and combined:
  `Magic` goes with anything, `Damage.*` is only the damage type. A fireball hit is `Damage.Fire` +
  `Damage.Blast` + `Magic`, a torch hit `Damage.Fire`; "magical fire only" is a query, not a tag.
  `Damage.Magic` (a share of a hit that is magic damage) and `Magic` (the use was magical) are two tags
  for two questions -- see "Damage types and immunities".
- **Implied tags:** `IActionActivator.ImpliedTags` (Spell → `Spell` + `Magic`, Scroll →
  `Item.Consumable.Scroll` + `Spell` + `Magic`, Potion → `Item.Consumable.Potion`, Wand → `Item.Wand` + `Spell` + `Magic`;
  a scroll and a wand add their spell's, a wand less its ability scores)
  are unioned in by `ActionDefinition`/`ItemDefinition` at construction, so every copy of a definition
  carries them, including ones never registered in a catalog. A `with` that swaps the activator kind
  keeps the old kind's implied tags. A mastered scroll's spell drops the scroll's `Item.*` tags.
- **A tag a stack holds:** `Item.Junk` is the player's mark on a stack, never on a definition, so content naming it is refused
  (`ContentTagValidation.CanBeHeld`). Whatever asks for a stack's categories asks `InventoryTagQueries.IsInCategory`, not
  `definition.Tags`; see "Junk".
- **Consumers:** `StatModifierComponent.ConditionTag` is a `GameplayTag` (`None` = unconditional),
  matched parent-aware -- a `Damage.Fire` resistance covers any `Damage.Fire.*`, the melee penalty and
  lockout cover Unarmed. `ShopComponent.AcceptedItems` is a shared `GameplayTagQuery?` (null = any).
  Presentation shows `GameplayTagRegistry.GetDisplayName` (declared name, else last segment); the
  registry reaches it through `GameCatalogs.GameplayTags`, `InventoryServices`, and the Health / Item
  Details windows' constructors.
- **Cost:** headless A/B against the enum build (2026-09-30, seed 1, frames 600-3600): same world
  fingerprint, no system beyond noise; `ComplexHealthRegenSystem` -0.3%, `SimpleHealthRegenSystem`
  -0.4%, `EcsContext.Update` -0.3%.
