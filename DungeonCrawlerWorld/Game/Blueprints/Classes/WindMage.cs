using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>Wind Mages deal 10% more lightning damage.</summary>
/// <remarks>TEMPORARY: a simple class for testing how classes are gained.</remarks>
public static class WindMage
{
    public static readonly Guid Id = FourSeasons.WindMageId;
    public const string Name = "Wind Mage";

    private const float DamageMultiplier = 0.10f;

    public static readonly BlueprintDefinition StaticCharge = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000401"), "Static Charge")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, DamageMultiplier, ConditionTag: GameTags.DamageLightning)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [StaticCharge.Id], Class = new ClassFacet { IsStartingClass = true, Advancement = FourSeasons.Advancement } };
}
