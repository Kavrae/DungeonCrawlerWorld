using Game.Modules.StatModifiers;

namespace Game.Blueprints.Classes;

/// <summary>Oak Fell is gained only from its achievement, on top of any other class: 10% more maximum health and 10% faster health regeneration.</summary>
/// <remarks>TEMPORARY: a simple class for testing a class granted by an achievement.</remarks>
public static class OakFell
{
    public static readonly Guid Id = new("c1a55e50-1ce0-4a6e-9b3d-000000000008");
    public const string Name = "Oak Fell";

    private const float HealthMultiplier = 0.10f;
    private const float HealthRegenMultiplier = 0.10f;

    public static readonly BlueprintDefinition Heartwood = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000801"), "Heartwood")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, HealthMultiplier)],
    };

    public static readonly BlueprintDefinition DeepRoots = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000802"), "Deep Roots")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, HealthRegenMultiplier)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [Heartwood.Id, DeepRoots.Id], Class = new ClassFacet() };
}
