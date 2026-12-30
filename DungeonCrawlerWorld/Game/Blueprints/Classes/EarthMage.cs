using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>Earth Mages take 10% less physical damage.</summary>
/// <remarks>TEMPORARY: a simple class for testing how classes are gained.</remarks>
public static class EarthMage
{
    public static readonly Guid Id = FourSeasons.EarthMageId;
    public const string Name = "Earth Mage";

    private const float DamageMultiplier = -0.10f;

    public static readonly BlueprintDefinition StoneSkin = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000301"), "Stone Skin")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, DamageMultiplier, ConditionTag: GameTags.DamagePhysical)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [StoneSkin.Id], Class = new ClassFacet { IsStartingClass = true, Advancement = FourSeasons.Advancement } };
}
