using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>The Ice Mage subclass: 20% less fire damage taken, on top of an Ice Mage's own.</summary>
/// <remarks>TEMPORARY: a simple class for testing how classes are gained.</remarks>
public static class Cryomancer
{
    public static readonly Guid Id = new("c1a55e50-1ce0-4a6e-9b3d-000000000005");
    public const string Name = "Cryomancer";

    private const float DamageMultiplier = -0.20f;

    public static readonly BlueprintDefinition DeepFrost = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000501"), "Deep Frost")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, DamageMultiplier, ConditionTag: GameTags.DamageFire)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [DeepFrost.Id], Class = new ClassFacet() };
}
