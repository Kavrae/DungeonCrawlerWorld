using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>The Fire Mage subclass: 20% more fire damage, on top of a Fire Mage's own.</summary>
/// <remarks>TEMPORARY: a simple class for testing how classes are gained.</remarks>
public static class Pyromancer
{
    public static readonly Guid Id = new("c1a55e50-1ce0-4a6e-9b3d-000000000006");
    public const string Name = "Pyromancer";

    private const float DamageMultiplier = 0.20f;

    public static readonly BlueprintDefinition WhiteHeat = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000601"), "White Heat")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, DamageMultiplier, ConditionTag: GameTags.DamageFire)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [WhiteHeat.Id], Class = new ClassFacet() };
}
