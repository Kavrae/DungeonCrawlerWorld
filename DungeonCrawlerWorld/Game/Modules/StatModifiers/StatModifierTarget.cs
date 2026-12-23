namespace Game.Modules.StatModifiers;

/// <summary> Which stat a StatModifierComponent affects. </summary>
/// <remarks>Extensible the same way StatusEffectType is -- new stats add new members here as something needs to modify them. </remarks>
/// <cleanupVersion>1</cleanupVersion>
public enum StatModifierTarget : byte
{
    OutgoingDamage,
    MaximumHealth,

    /// <summary>Layers on top of SimpleHealthRegenSystem's live-computed (Constitution-derived) base regen amount. Not a stored base value of its own; there's nothing left to modify in place, StatModifierMath.GetEffectiveValues is applied to the freshly-computed amount each visit.</summary>
    HealthRegen,

    MaximumMana,

    /// <summary>Mirrors HealthRegen -- layers on top of ManaRegenSystem's live-computed (Intelligence-derived) base regen amount. Unused by any built-in content today; kept for symmetry so equipment/buffs have the same seam Health already gets.</summary>
    ManaRegen,

    /// <summary>Damage an entity receives, consumed at HealthDamage.Apply -- the single chokepoint for every damage source (abilities, Burning, Poison, contact hazards) -- so a reduction here applies uniformly regardless of what dealt the damage. A modifier can scope itself to e.g. GameTags.DeliveryMelee via StatModifierComponent.ConditionTag rather than needing its own dedicated target (see that field's own doc comment) -- this is how the former, now-removed MeleeOutgoingDamage/melee-only-incoming special cases are expressed today.</summary>
    IncomingDamage,

    /// <summary>Chance (0..1) DirectDamage rolls a crit, consumed via StatModifierMath.GetEffectiveValue against CritMath.BaseCritChance. Lets equipment/buffs (e.g. a stacking, self-granted "Double Tap" modifier) raise a caster's own crit chance the same generic way anything already modifies OutgoingDamage.</summary>
    CritChance,

    /// <summary>Multiplier DirectDamage applies to a fully-scaled hit once CritChance rolls a crit, consumed via StatModifierMath.GetEffectiveValue against CritMath.BaseCritMultiplier.</summary>
    CritMultiplier,

    /// <summary>How long a step takes, on top of its Dexterity-derived length (MovementCooldown.ResolveStepFrames). ActionLockFrames doesn't touch it. BodyPartEffectsSystem grants a multiplicative debuff here as an entity's own Leg/Foot body parts take damage.</summary>
    MovementCooldownFrames,

    /// <summary>Heal amount a caster/source gives out, consumed at HealthHeal.Apply before IncomingHealing -- the healing counterpart to OutgoingDamage. A melee-only lifesteal-style heal buff would use ConditionTag: GameTags.DeliveryMelee here rather than a dedicated target.</summary>
    OutgoingHealing,

    /// <summary>Heal amount an entity receives, consumed at HealthHeal.Apply -- the healing counterpart to IncomingDamage, applying uniformly to every heal source unless scoped via ConditionTag.</summary>
    IncomingHealing,

    /// <summary>Scales a newly-granted Buff-polarity StatModifierComponent's own DurationFrames, consumed at StatModifierGrant.Apply against the caster (context.SourceEntityId) -- e.g. "buffs you cast on others last longer". Also scales an ImmunityGrant's own DurationFrames, since granting immunity is unambiguously a Buff.</summary>
    OutgoingBuffDuration,

    /// <summary>Scales a newly-granted Buff-polarity StatModifierComponent's own DurationFrames, consumed at StatModifierGrant.Apply against the target (context.TargetEntityId) -- e.g. "buffs you receive last longer". Also scales an ImmunityGrant's own DurationFrames.</summary>
    IncomingBuffDuration,

    /// <summary>Scales a newly-granted Debuff-polarity StatModifierComponent's own DurationFrames, consumed at StatModifierGrant.Apply against the caster (context.SourceEntityId) -- e.g. "debuffs you inflict last longer". Also scales the duration a StatusEffectGrant names for a Debuff status effect (EffectDurations.Scale), against the source entity and conditional on the activator's tags; a grant naming none (an aura's Poison) keeps the effect's own default, unscaled.</summary>
    OutgoingDebuffDuration,

    /// <summary>Scales a newly-granted Debuff-polarity StatModifierComponent's own DurationFrames, consumed at StatModifierGrant.Apply against the target (context.TargetEntityId) -- e.g. "debuffs against you expire faster". Also scales the duration a StatusEffectGrant names for a Debuff status effect (EffectDurations.Scale), against the entity it lands on. Burning has no independent duration to scale (a stack's own decay -- 1 removed per tick -- is its only duration signal, and that same StackCount also drives its damage), so this never applies to Burning.</summary>
    IncomingDebuffDuration,

    // AbilityScoreType's 7 members, mirrored 1:1 -- lets equipment/class/buffs grant a
    // StatModifierComponent targeting an ability score via the existing StatModifierEffects.Apply,
    // with no new grant API. See AbilityScoreEffects for the write path that keeps
    // AbilityScoresComponent total in sync when one of these is granted or expires.
    Strength,
    Intelligence,
    Constitution,
    Dexterity,
    Charisma,
    Luck,
    Wisdom,

    // Each pair below scales one amount an effect entry carries (EffectModifiers.Scale): Outgoing against
    // the entity causing it, when there is one, then Incoming against the entity it lands on. Tag-
    // conditional through StatModifierComponent.ConditionTag like every other target.

    /// <summary>Mana a DirectManaRestore gives out.</summary>
    OutgoingManaRestore,

    /// <summary>Mana a DirectManaRestore restores to whoever receives it.</summary>
    IncomingManaRestore,

    /// <summary>Mana a ManaDrain takes, by its cause -- a toggle's upkeep is its holder's own.</summary>
    OutgoingManaDrain,

    /// <summary>Mana a ManaDrain takes from whoever pays it.</summary>
    IncomingManaDrain,

    /// <summary>Stacks a StatusEffectGrant applies, by its cause.</summary>
    OutgoingStatusStacks,

    /// <summary>Stacks a StatusEffectGrant applies to whoever receives them.</summary>
    IncomingStatusStacks,

    /// <summary>The chance a ChainedEffect triggers, by its cause.</summary>
    OutgoingProcChance,

    /// <summary>The chance a ChainedEffect triggers on whoever it lands on.</summary>
    IncomingProcChance,

    /// <summary>The power of an aura an AuraSourceGrant grants, by its cause.</summary>
    OutgoingAuraPower,

    /// <summary>The power of an aura an AuraSourceGrant grants to the entity radiating it (none for an anchor).</summary>
    IncomingAuraPower,

    /// <summary>The size of an aura an AuraSourceGrant grants, by its cause.</summary>
    OutgoingAuraSize,

    /// <summary>The size of an aura an AuraSourceGrant grants to the entity radiating it (none for an anchor).</summary>
    IncomingAuraSize,

    /// <summary>Health a HealthDrain takes, by its cause -- a health cost is its user's own.</summary>
    OutgoingHealthDrain,

    /// <summary>Health a HealthDrain takes from whoever pays it. Damage reduction (IncomingDamage) never applies to it.</summary>
    IncomingHealthDrain,

    /// <summary>The entity's standard action lock, on top of its Dexterity-derived length (StandardActionLockFrames) -- every lock that doesn't state its own duration. Steps aren't locks (MovementCooldownFrames). Negative is faster.</summary>
    ActionLockFrames,

    /// <summary>The weight of every NPC behavior serving the Aggression drive (NpcDrives.Aggression): fighting.</summary>
    BehaviorAggression,

    /// <summary>The weight of every NPC behavior serving the Caution drive (NpcDrives.Caution): healing, running away. The Dread Aura's fear.</summary>
    BehaviorCaution,
}
