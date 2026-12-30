using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>Ice Mages take 10% less fire damage. With Fire Mage they hold Frostfire (Combinations.Frostfire).</summary>
/// <remarks>TEMPORARY: a simple class for testing several classes held at once.</remarks>
public static class IceMage
{
    public static readonly Guid Id = FourSeasons.IceMageId;
    public const string Name = "Ice Mage";

    private const float IncomingFireDamageMultiplier = -0.10f;

    public static readonly BlueprintDefinition ColdBlood = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000101"), "Cold Blood")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, IncomingFireDamageMultiplier, ConditionTag: GameTags.DamageFire)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [ColdBlood.Id], Class = new ClassFacet { IsStartingClass = true, Subclasses = [Cryomancer.Id], Advancement = FourSeasons.Advancement } };
}
