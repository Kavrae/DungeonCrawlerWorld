# Plan: Buffs and debuffs from the same source don't stack

**Status:** Written 2026-12-24, nothing built. The rule itself is settled in TODO.md ("Buffs and debuffs from the same
source don't stack"). Decisions 1-7 are proposals; the three under "Questions" need your answer.

## Goal

Using the same thing twice renews its buff and never doubles it. Different things still add up. This holds for every
action, item, aura and terrain, with nothing to set on each record.

## Today

Found by reading the code; not reproduced in a running game.

- **A `StatModifierGrant` stacks unless its record says otherwise.** Its `Stacking` field has three values: `Add` (the
  default), `RefreshFromSameSource` and `RefreshFromAnySource`.
- **The exploit is in five items**, the only records using the default: the Draughts of Insulation, Plenty, Thrift, Venom
  and Radiance. Two Draughts of Insulation multiply to a quarter of fire damage taken, three to an eighth.
- **"Same source" means the wrong thing.** A refresh compares the `ActionSource`: which entity used it, plus the *name* of
  what it used.
  - Two creatures casting one buff on the same target stack it.
  - Two definitions with the same name used by one entity count as one source.
  - The TODO says two different potions drunk by one player count as the same source. That is no longer so: the source now
    records what was used, though only by name.
- **An aura has to opt out.** Its credited source changes with its strongest contributor, so Dread needs
  `RefreshFromAnySource`. An aura that forgets it adds a modifier every second.
- **A refresh can shorten a buff**, since it replaces the expiry.
- **Immunities** already refresh, but by entity and name, so two casters give two instances.
- **Activation disables** already follow the rule: a second grant from the same entry extends the first.
- **Status effects** have their own stack limits and don't change.

## Decisions

### 1. The source is the definition that granted it, by Guid

- `EffectContext` gains a required `GrantorId`: the Guid of the action, item, aura or terrain whose effects are being
  applied. Being required, no applier can forget it.
- It is separate from `Source`, which stays what it is: who gets the credit, and the name a tooltip shows.
- A chained effect keeps the grantor of what triggered it.
- An action a race overrides keeps the action's Guid, and a wand with fewer charges keeps the wand's. Both count as the
  same source as the original.

### 2. Refreshing is the only behaviour

- `StatModifierStacking` and the `Stacking` field are removed, and with them the content key `"st"`.
- `RefreshFromAnySource` isn't needed any more: every Dread Idol radiates the one Dread aura, so they share a grantor.
- Two grants are the same modifier when grantor, target, operation, polarity and condition tag all match. Draught of
  Radiance therefore still gives both of its modifiers (aura power and aura size).

### 3. What a second grant does

| The new grant is | Result |
|---|---|
| Equal in strength | One modifier. It keeps the **later** of the two expiries, so a renewal never shortens it. |
| Stronger | It replaces the held one: strength, expiry and credit. |
| Weaker | Nothing changes. |

- Equal is the only case today's content reaches. The others need one definition at two strengths, such as an override
  that changes a buff or, later, a spell that levels.
- Strength is the size of the magnitude, ignoring its sign.
- An equal renewal credits whoever renewed it last, as immunities already do.
- This matches auras, where the strongest wins.

### 4. One definition can't grant the same modifier twice

Under Decision 2, a record with "+20% damage for 10s" and "+10% damage for 60s" would hold only one of them. The build
refuses such a record at its file, line and column, and the Workshop shows it as an error. No current record does this.

### 5. Modifiers that aren't grants keep adding

Races, classes, shrine durability, the player's kit and injured body parts add their modifiers directly, not through an
effect. They hold no grantor (`Guid.Empty`), and a grant never matches one. A Goblin Engineer keeps both of its bonuses.

### 6. Immunities use the same key

- `ImmunityComponent` gains the `GrantorId`, and it replaces the entity-and-name comparison (`Immunities.IsSameGrantor`).
- A race's immunity uses its blueprint's Guid.
- A toggle's immunity stays separate, under its own key.
- The Health window still lists one line per source. The difference is that two casters of one spell now show as one.

### 7. No new text

- Item Details gets no "Stackable" line, as the TODO says.
- The Health window and HUD need no code: they show one modifier because one is held.

## Work

### Phase 1: stat modifiers

- **Before starting:** save a Release baseline (`pre-non-stacking-buffs`). The working tree holds unfinished body plan
  work, so take it once that is settled, or the comparison measures both.
- **Rule:** `EffectContext.GrantorId`, set in `EffectContext.FromEntity` (action, item), `AuraSystem`,
  `TerrainContactSystem`, `ActivationPreviews` and `FallingDrops` (`Guid.Empty`: it only deals damage).
- **Storage:** `StatModifierComponent.GrantorId`, `init` and `[ReadOnlyProperty]`, so entity snapshots save it.
- **Grant:** `StatModifierEffects.ApplyOrRefresh` takes the grantor and applies Decision 3. `StatModifierGrant` always
  calls it. `StatModifierEffects.Apply` stays for Decision 5, and its comment says so.
- **Validation:** Decision 4, as a per-record check in `ContentChecks`, so the Workshop and saves use it too.
- **Content:** remove `"st"` from Battle Fury, Dread, Holy Ground and the two "copy" actions in master, and from
  ExampleMod's three records. `CoreModule`'s content version goes from 4 to 5, which rewrites the table headers.
- **Your installed ExampleMod** uses the old key and would be rejected at startup. Redeploy it with
  `dotnet build -p:DeployToGame=true`. None of your saves use the key.
- **Tests:**
  - the same potion twice holds one modifier with the later expiry; two different potions hold two;
  - two casters of one action hold one, credited to the later caster;
  - two definitions with the same name hold two;
  - stronger, weaker and shorter second grants;
  - two Dread Idols hold one Dread; Holy Ground still holds one and expires on time;
  - a direct modifier with identical values is never refreshed by a grant;
  - a record with a duplicate grant fails at its position;
  - every built-in action and item, applied twice, holds no more modifiers than applied once. This also covers records
    added later.
- **Replaced tests:** `StatModifierGrant_Add_HoldsOnePerGrant` and the two `RefreshFrom...` source tests in
  `EffectOriginTests`, plus `StatModifierRefreshTests`.
- **In game:**
  - Drink two Draughts of Insulation: the Health window shows one -50% fire and one -50% toxic, back at 10 minutes.
    The second potion may poison you, as today.
  - Drink a Draught of Thrift as well: it appears beside them.
  - Use Battle Fury, then stand on Holy Ground: both hold, and Holy Ground's timer keeps topping up.
  - Stand between two Dread Idols, if you can place them: creatures there hold one Dread.
  - In the Workshop, a potion's modifier no longer has a Stacking row.

### Phase 2: immunities

- Decision 6, in `Immunities.Grant`, `ImmunityGrant` and `EntityBuilder.GrantImmunities`.
- **Tests:** two casters hold one instance; two different potions hold two, each with its own time; a race's permanent
  immunity stays beside a potion's; a toggle's is untouched; a snapshot saves and restores the grantor.
- **In game:** drink a Vial of Warding, then a Cure Poison Potion. The Toxic Immunity tooltip lists both with their own
  times. A second Vial renews its own line and adds none.

### Phase 3: measure and document

- **Headless A/B** against the baseline. The risk is size: a Guid adds 16 bytes to every stat modifier and immunity, and
  every goblin holds at least one modifier. If damage or memory measurably suffers, store a 4-byte session handle instead,
  saved in snapshots by its Guid.
- **IMPLEMENTATION-NOTES:** a new section, the "Stackable" line's TODO reference, and the immunity notes.
- **CLAUDE.md:** the Holy Ground rule (`Stacking: RefreshFromSameSource`), Dread's grant, and the immunity bullet.
- **TODO.md:** delete the entry.

## Not in this plan

- **Buffs to maximum health or ability scores.** `StatModifierGrant` adds the modifier directly. It skips
  `MaximumHealthShift`, which moves current health along with the maximum, and the ability score recalculation. No current
  record grants either, but the first one that does will be wrong. Worth its own TODO entry.
- **Toggles and stances.** A toggle can't hold a permanent stat modifier yet. When it can, its modifier should be held
  under the toggle's key, as immunities are.
- **Crafted variants.** Two crafted potions with the same effect have different Guids, so they stack. That follows the rule
  as written, but crafting many near-identical potions would bring the exploit back. Decide it with crafting.

## Questions

1. **Is a scroll the same source as its spell?**
   - Proposed: **yes**. A scroll casts its spell, so reading one while the spell's buff runs renews it.
   - The TODO's wording ("the action, the item") would make them two sources that stack.
   - Neither of today's scrolls (Healing, Torch) grants a buff, so this only sets the rule for later.
2. **Two casters, one buff: one modifier?**
   - Proposed: **yes**, as the TODO says the source "is not the entity that used it".
   - The cost is that a group of the same creature can't pile one debuff onto you, or one buff onto an ally.
3. **When strengths differ, keep the stronger?**
   - Proposed: **yes** (Decision 3).
   - The alternative is that the newest always wins, which is simpler but lets a weak cast overwrite a strong one.
