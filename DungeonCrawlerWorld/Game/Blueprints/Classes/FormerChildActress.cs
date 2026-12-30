namespace Game.Blueprints.Classes;

/// <summary>Former Child Actresses never take a subclass: from floor 3 they choose another starting class for each floor, and keep some of what it gave when the floor ends.</summary>
/// <remarks>TEMPORARY: it grants nothing of its own yet.</remarks>
public static class FormerChildActress
{
    public static readonly Guid Id = new("c1a55e50-1ce0-4a6e-9b3d-000000000007");
    public const string Name = "Former Child Actress";

    private const int FirstTemporaryClassFloor = 3;
    private const float FeatureKeepChance = 0.25f;

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Class = new ClassFacet
        {
            IsStartingClass = true,
            Advancement = [new(FirstTemporaryClassFloor) { IsForEachFloor = true, OffersStartingClasses = true, FeatureKeepChance = FeatureKeepChance }],
        },
    };
}
