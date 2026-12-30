using Game.Blueprints.Classes;
using Game.Modules.Actions;

namespace Game.Blueprints.Combinations;

/// <summary>What Ice Mage and Fire Mage give together: the Frostfire Bolt spell and the Frostfire Ward toggle.</summary>
/// <remarks>TEMPORARY: a simple combination for testing, like its two classes.</remarks>
public static class Frostfire
{
    public static readonly Guid Id = new("c1a55e50-1ce0-4a6e-9b3d-000000001001");
    public const string Name = "Frostfire";

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        ClassCombination = new ClassCombinationFacet([IceMage.Id, FireMage.Id]),
        Actions = [new ActionGrant(BuiltInActionIds.FrostfireBolt), new ActionGrant(BuiltInActionIds.FrostfireWard)],
    };
}
