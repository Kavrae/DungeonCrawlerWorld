using Engine.ECS.Properties;
using Engine.Tags;
using Game.World;

namespace Game.Modules.StatModifiers.Components;

/// <summary>
/// One active modifier from one source -- an entity holding N of these (MultiComponentPool,
/// same shape as StatusEffectStack/ActionInstanceComponent) has N modifiers, which may target
/// the same or different stats and stack freely. Never mutates the stat it targets: every
/// reader recomputes the effective value from the stat's own untouched base plus whichever
/// modifiers are currently active (see StatModifierMath.GetEffectiveValue) -- so nothing about
/// this component changes after Add except when its grantor grants it again
/// (StatModifierEffects.ApplyOrRefresh); it is removed outright by StatModifierExpirySystem once
/// ExpiresAtFrame arrives.
///
/// CanModify is stored for a future effect that would target other modifiers directly (e.g.
/// shortening active debuffs' remaining duration) -- distinguishing which modifiers are
/// themselves eligible to be modified prevents that kind of effect from being able to target
/// itself or chain into infinite recursion. No such effect exists yet; this pass only carries
/// the field.
///
/// ConditionTag gates this modifier on the current activation's own Tags (EffectContext.
/// ActivatorTags/ItemDefinition.Tags) rather than always being active -- GameplayTag.None means
/// unconditional (most modifiers). Matching is parent-aware: a Damage.Fire condition applies to an
/// activation tagged with any Damage.Fire descendant. See StatModifierMath.GetEffectiveValue's
/// activeTags parameter, the single place this is consumed.
/// </summary>
/// <remarks>
/// Not itself a timer-wheel timer: an entity's modifiers share one per-entity timer
/// (ExpiringStatModifierComponent, the earliest deadline among them), so N modifiers cost one
/// wheel entry rather than N. See StatModifierExpirySystem.
/// </remarks>
/// <param name="expiresAtFrame">The simulation frame this modifier is removed on -- FrameDeadline.After(now, duration), or FrameDeadline.Never for a permanent modifier.</param>
[DescribedComponent]
public partial struct StatModifierComponent(
    StatModifierTarget target,
    StatModifierOperation operation,
    StatModifierPolarity polarity,
    bool canModify,
    float magnitude,
    uint expiresAtFrame,
    ActionSource source,
    GameplayTag conditionTag = default,
    Guid grantorId = default)
{
    public StatModifierTarget Target { get; init; } = target;
    public StatModifierOperation Operation { get; init; } = operation;
    public StatModifierPolarity Polarity { get; init; } = polarity;
    public bool CanModify { get; init; } = canModify;
    public float Magnitude { get; init; } = magnitude;

    /// <summary>FrameDeadline.Never means "never expires" -- StatModifierExpirySystem never schedules a modifier at this value, so an entity holding only permanent modifiers costs nothing.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint ExpiresAtFrame { get; set; } = expiresAtFrame;
    [ReadOnlyProperty]
    public ActionSource Source { get; init; } = source;
    public GameplayTag ConditionTag { get; init; } = conditionTag;

    /// <summary>The definition whose effect granted this (EffectContext.GrantorId), which a second grant of the same modifier is matched by, or the blueprint that declares it, which it is taken back by; Guid.Empty for any other, which no grant ever matches.</summary>
    [ReadOnlyProperty]
    public Guid GrantorId { get; init; } = grantorId;
}
