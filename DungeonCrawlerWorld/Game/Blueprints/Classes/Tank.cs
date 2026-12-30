using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;

namespace Game.Blueprints.Classes;

/// <summary>Tanks have 10% more max health than their race baseline, plus 10% more health regeneration.</summary>
/// <remarks>
/// If a race blueprint already ran, Tank boosts whichever health it established. If not (Tank built
/// standalone, or composed before a race), Tank also grants a simple baseline, so the class's
/// mechanic still functions; a race that comes later averages that baseline with its own health.
/// The baseline stays when the class goes.
/// </remarks>
public static class Tank
{
    public static readonly Guid Id = new("45ddf671-3f76-4e23-9ac3-7a588282ec35");
    public const string Name = "Tank";

    private const short BaselineMaximumHealth = 100;
    private const float MaximumHealthBonusMultiplier = 0.10f;
    private const float HealthRegenBonusMultiplier = 0.10f;

    public static readonly BlueprintDefinition Toughness = new(new("45ddf671-3f76-4e23-9ac3-7a588282ec01"), "Toughness")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, MaximumHealthBonusMultiplier)],
    };

    public static readonly BlueprintDefinition FastRecovery = new(new("45ddf671-3f76-4e23-9ac3-7a588282ec02"), "Fast Recovery")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, HealthRegenBonusMultiplier)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [Toughness.Id, FastRecovery.Id], Build = Build, Class = new ClassFacet { IsStartingClass = true } };

    private static void Build(BlueprintContext context)
    {
        if (!context.ComponentManager.GetPackedPool<SimpleHealthComponent>().Has(context.EntityId))
        {
            MaximumHealthShift.MergeBaseMaximum(context.ComponentManager, context.Definitions, context.EntityId, BaselineMaximumHealth);
        }
    }
}
