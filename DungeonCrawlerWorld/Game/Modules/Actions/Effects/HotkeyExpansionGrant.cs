using Game.Effects;

namespace Game.Modules.Actions.Effects;

/// <summary>Permanently unlocks more Expansion hotkey slots for the player, or lets anything else with an inventory hold more stacks.</summary>
/// <remarks>Only the player has hotkeys. Any other target with an inventory holds Slots more stacks instead (InventoryStackExpansion); an unlimited one (a shop), or one with no inventory, gains nothing.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed record HotkeyExpansionGrant(byte Slots) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Beneficial;

    public EffectOutcome Apply(in EffectContext context)
    {
        if (Slots <= 0)
        {
            return EffectOutcome.NoEffect;
        }

        if (context.TargetEntityId != context.Services.PlayerQuery.PlayerEntityId)
        {
            return context.Services.InventoryStackExpansion.TryAddStackCapacity(context.TargetEntityId, Slots) ? EffectOutcome.Applied : EffectOutcome.NoEffect;
        }

        if (!context.Services.HotkeyExpansionUnlocks.Has(context.TargetEntityId))
        {
            return EffectOutcome.NoEffect;
        }

        HotkeyExpansion.Apply(context.Services.HotkeyExpansionUnlocks, context.TargetEntityId, Slots);
        return EffectOutcome.Applied;
    }
}
