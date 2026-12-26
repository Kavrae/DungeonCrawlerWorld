# Scrolls cast their spell; Intelligence scales spells; dodges and disabled grants (2026-11-26)

- **A scroll is its spell.** `ScrollActivator(SpellId, Spell)`: the Guid as its record names it (so a disabled spell's
  replacement never rewrites the line) and the spell it resolves to, decoded through the content's references
  (`ContentObject.Reference<ActionDefinition>`) as an aura grant holds its aura. Its targeting and timing are the
  spell's, the cooldown left out (a scroll is used up); its implied tags are a scroll's plus all the spell's, so
  `Trait.Dodgeable` and `Effect.Healing` carry over. `ItemDefinition` takes a scroll's effects from the spell whatever is
  passed; the item codec writes none and fails a scroll record holding any. Its activation effects are the item's own,
  never the spell's: **a scroll costs nothing but itself.** `ScrollContentValidation`: the spell has a `SpellActivator`
  and isn't a toggle. A scroll naming no spell doesn't decode, so mastery teaches a spell that exists and synthesises
  nothing.
- **The spell is fixed for the session.** Every reference source resolves it -- `GameContent` (redirects followed),
  `ContentStore` (the session's catalog: a crafted scroll may name a crafted spell), entity snapshots, the Workshop's
  workspace. `ContentCatalogLoader` registers a scroll's spell with it, and settles a save's actions before its items,
  so a scroll holds the spell the catalog does.
- **Later, recorded only:** a scroll holds its spell **at a set level** once spells have levels (a field with a default,
  no file changes); scroll skills are modifiers conditional on `Item.Consumable.Scroll`; a crafted scroll is a
  persistent item record naming a spell; a scroll with effects of its own, or several spells, is TODO.md's "Advanced
  Scrolls".
- **Intelligence scales every spell** (`SpellScalingEffects`, was `ScrollScalingEffects`): a 1x-4x multiplier over
  Intelligence 1-300 on maximum range, area and effect durations, for any use whose activator implies `Spell` -- cast,
  read from a scroll, a tome's, a mastered one. Not costs, not minimum range; NPCs by their own Intelligence.
  `ActivationEffectResolver.Apply` works out the duration multiplier itself, so actions and items share it; the
  breakdown reads "Intelligence (spell)" (`ValueContributionKind.SpellIntelligence`).
- **A dodge is what it does** (`Dodges.IsDodge`: its own effects hold a `DodgeActivation`), never Dodge's Guid, so an
  enhanced dodge -- an NPC's default, a learned one, a race's override -- goes on its key like Dodge
  (`ActionTargetingController.TryDodgeAtOnce` asks `Dodges.IsDodge` of the player's effective definition). A dodge steps one tile (`Dodges.StepTiles`); a longer range is refused
  until longer steps exist (TODO.md "Enhanced dodges").
- **A disabled action's grant is its replacement's.** `Catalog.ResolveId` (Engine) follows redirects; `EntityActions`
  takes every Guid it is asked about and every grant it holds -- the entity's own, applied parts', its blueprint's,
  Core, cooldowns -- as the action it resolves to, so an entity granted both is granted one action, listed once, with
  one cooldown, and a hotkey bound to the old Guid uses the replacement. Among grants resolving to one action, one
  naming it directly wins. Blueprint grants are never stored per entity, which is why this is done where grants are
  read rather than only where they are made.
- **The Workshop's index sees grants in code**: a blueprint's `Actions` as "grants it, in code" or, for a `Derived`
  recipe, "derives its own from it, in code" (`ContentReferenceKind.GrantsAction`/`DerivesAction`), beside
  `UsesActions`. Every shipped action is named by code, so Delete and Cascade are refused for all of them.
