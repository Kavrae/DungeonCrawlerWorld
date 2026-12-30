using Game.Modules.StatModifiers;
using Game.Tags;

namespace Game.Blueprints.Classes;

/// <summary>Fire Mages deal 10% more fire damage. With Ice Mage they hold Frostfire (Combinations.Frostfire).</summary>
/// <remarks>TEMPORARY: a simple class for testing several classes held at once.</remarks>
public static class FireMage
{
    public static readonly Guid Id = FourSeasons.FireMageId;
    public const string Name = "Fire Mage";

    private const float OutgoingFireDamageMultiplier = 0.10f;

    public static readonly BlueprintDefinition InnerFlame = new(new("c1a55e50-1ce0-4a6e-9b3d-000000000201"), "Inner Flame")
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, OutgoingFireDamageMultiplier, ConditionTag: GameTags.DamageFire)],
    };

    public static readonly BlueprintDefinition Definition = new(Id, Name) { Includes = [InnerFlame.Id], Class = new ClassFacet { IsStartingClass = true, Subclasses = [Pyromancer.Id], Advancement = FourSeasons.Advancement } };
}
