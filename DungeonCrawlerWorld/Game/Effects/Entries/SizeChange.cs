using Engine.ECS.Systems;
using Game.Modules.Core.Components;
using Game.Modules.StatModifiers;
using Game.Spawning;

namespace Game.Effects.Entries;

/// <summary>Grows or shrinks context.TargetEntityId by one tile each way for DurationFrames, through SizeChanges; a single-tile one shrinks to Tiny, and a Tiny one grows to a single tile.</summary>
/// <remarks>
/// Only a creature or its corpse changes size: a chest or a shop doesn't. One that is already as large or small as
/// it can be, or has no room to grow, is left as it is.
/// </remarks>
public sealed record SizeChange(SizeChangeDirection Direction, ushort DurationFrames) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Neutral;

    public IReadOnlyList<(StatModifierTarget Outgoing, StatModifierTarget Incoming)> AmountModifiers => EffectDurations.ModifiersFor(StatModifierPolarity.Buff);

    public void PreviewAmounts(in EffectContext context, EffectAmountPreview preview)
    {
        preview.Begin(EffectAmount.Duration, DurationFrames);
        preview.End(EffectDurations.Scale(in context, DurationFrames, StatModifierPolarity.Buff) ?? 0);
    }

    public EffectOutcome Apply(in EffectContext context)
    {
        var services = context.Services;
        if (!new LivingCreatures(services.ComponentManager, services.Definitions).ContainsOrCorpseOf(context.TargetEntityId))
        {
            return EffectOutcome.NoEffect;
        }

        var durationFrames = EffectDurations.Scale(in context, DurationFrames, StatModifierPolarity.Buff) ?? 0;
        return durationFrames > 0 && services.SizeChanges.TryChange(context.TargetEntityId, Direction, FrameDeadline.After(context.Now, durationFrames))
            ? EffectOutcome.Applied
            : EffectOutcome.NoEffect;
    }
}
