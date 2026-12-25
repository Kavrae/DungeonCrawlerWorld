using Game.Modules.Sight;
using Game.Modules.Sight.Components;

namespace Game.Effects.Entries;

/// <summary>Gives context.TargetEntityId a sense of the layer next to its own (LayerSenses).</summary>
/// <remarks>Held by a toggle (context.HeldGrantKey set), it is a sense of the toggle's own, taken back by Revert when the toggle goes off; otherwise it lasts for good. A sense from anything else stays.</remarks>
public sealed record LayerSenseGrant(LayerSense Sense) : IReversibleEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Beneficial;

    public bool GrantsUntilRevoked => true;

    public EffectOutcome Apply(in EffectContext context)
    {
        LayerSenses.Grant(context.Services.ComponentManager.GetMultiPool<LayerSenseComponent>(), context.TargetEntityId, Sense, context.HeldGrantKey ?? LayerSenseComponent.NoHeldGrantKey);
        return EffectOutcome.Applied;
    }

    public void Revert(in EffectContext context)
    {
        if (context.HeldGrantKey is { } heldGrantKey)
        {
            LayerSenses.RevokeHeld(context.Services.ComponentManager.GetMultiPool<LayerSenseComponent>(), context.TargetEntityId, Sense, heldGrantKey);
        }
    }
}
