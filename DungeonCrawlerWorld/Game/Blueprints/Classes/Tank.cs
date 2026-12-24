using Engine.ECS.Systems;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;

namespace Game.Blueprints.Classes;

/// <summary>Tanks have 10% more max health than their race baseline, plus 10% more health regeneration.</summary>
/// <remarks>
/// If a race blueprint already ran, Tank boosts whichever health it established. If not (Tank built
/// standalone, or composed before a race), Tank grants a simple baseline first, so the class's
/// mechanic still functions; a race that comes later averages that baseline with its own health.
/// </remarks>
public static class Tank
{
    public static readonly Guid Id = new("45ddf671-3f76-4e23-9ac3-7a588282ec35");
    public const string Name = "Tank";

    private const short BaselineMaximumHealth = 100;
    private const float MaximumHealthBonusMultiplier = 0.10f;
    private const float HealthRegenBonusMultiplier = 0.10f;

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Build = Build, Class = new ClassFacet() };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        var source = context.PartSource();

        if (!componentManager.GetPackedPool<SimpleHealthComponent>().Has(entityId))
        {
            MaximumHealthShift.MergeBaseMaximum(componentManager, context.Definitions, entityId, BaselineMaximumHealth);
        }

        MaximumHealthShift.ApplyModifier(componentManager, context.Definitions, entityId, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: MaximumHealthBonusMultiplier, expiresAtFrame: FrameDeadline.Never, source);

        StatModifierEffects.Apply(componentManager, entityId, StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: HealthRegenBonusMultiplier, expiresAtFrame: FrameDeadline.Never, source);
    }
}
