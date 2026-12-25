using Engine.ECS.Systems;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;

namespace Game.Effects.Entries;

/// <summary>Grants the immunity ImmunityId names (the content's Immunities table) to context.TargetEntityId: a hard gate on the damage types and status effects it lists (Immunities), not a scale.</summary>
/// <remarks>
/// DurationFrames (null = permanent) is scaled as a buff's is (EffectDurations.Scale) and turned into a deadline from
/// context.Now. Granted through Immunities.Grant, so an immunity the target already has from the same definition (context.GrantorId)
/// is extended, and one from another stays beside it with its own time. Permanent and held by a toggle
/// (context.HeldGrantKey set), it is an immunity of the toggle's own, taken
/// back by Revert when the toggle goes off; any other instance of it stays.
/// </remarks>
public sealed record ImmunityGrant(Guid ImmunityId, ushort? DurationFrames = null) : IReversibleEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Beneficial;

    /// <remarks>The duration of a timed immunity.</remarks>
    public IReadOnlyList<(StatModifierTarget Outgoing, StatModifierTarget Incoming)> AmountModifiers => DurationFrames is null ? [] : EffectDurations.ModifiersFor(StatModifierPolarity.Buff);

    public bool GrantsUntilRevoked => DurationFrames is null;

    public IEnumerable<Guid> ReferencedImmunities => [ImmunityId];

    public void PreviewAmounts(in EffectContext context, EffectAmountPreview preview)
    {
        if (DurationFrames is { } durationFrames)
        {
            preview.Begin(EffectAmount.Duration, durationFrames);
            preview.End(EffectDurations.Scale(in context, durationFrames, StatModifierPolarity.Buff) ?? 0);
        }
    }

    public EffectOutcome Apply(in EffectContext context)
    {
        var services = context.Services;
        var immunityId = services.ImmunityCatalog.GetId(ImmunityId);
        if (DurationFrames is null && context.HeldGrantKey is { } heldGrantKey)
        {
            Immunities.GrantHeld(services.Immunities, services.ImmunityCatalog, context.TargetEntityId, immunityId, heldGrantKey, context.Source);
            return EffectOutcome.Applied;
        }

        var durationFrames = EffectDurations.Scale(in context, DurationFrames, StatModifierPolarity.Buff);
        var expiresAtFrame = durationFrames is { } frames ? FrameDeadline.After(context.Now, frames) : FrameDeadline.Never;

        Immunities.Grant(services.Immunities, services.ImmunityCatalog, context.TargetEntityId, immunityId, expiresAtFrame, context.Source, context.GrantorId);
        return EffectOutcome.Applied;
    }

    /// <remarks>A timed immunity ends by its own expiry, and a permanent one granted outside a toggle has no key to be taken back under.</remarks>
    public void Revert(in EffectContext context)
    {
        if (DurationFrames is null && context.HeldGrantKey is { } heldGrantKey)
        {
            var services = context.Services;
            Immunities.RevokeHeld(services.Immunities, context.TargetEntityId, services.ImmunityCatalog.GetId(ImmunityId), heldGrantKey);
        }
    }
}
