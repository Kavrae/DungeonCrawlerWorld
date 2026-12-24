using Engine.ECS.Systems;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;

namespace Game.Blueprints.Objects;

/// <summary>What every shrine is built with: simple health and half damage from everything, and the immunities every shrine declares (Immunities): Fire -- so it can stand in lava --, Poison and Electrical.</summary>
/// <remarks>A shrine can be destroyed, and DeathSystem ends its aura when it is.</remarks>
public static class ShrineDurability
{
    private const float MaximumHealth = 100;

    private const float DamageResistance = 0.5f;

    /// <summary>What every shrine's definition declares it immune to.</summary>
    public static readonly Guid[] Immunities = [BuiltInImmunityIds.Fire, BuiltInImmunityIds.Toxic, BuiltInImmunityIds.Electrical];

    public static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        MaximumHealthShift.MergeBaseMaximum(componentManager, context.Definitions, entityId, MaximumHealth);

        StatModifierEffects.Apply(componentManager, entityId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: false, -DamageResistance, FrameDeadline.Never, context.PartSource());
    }
}
