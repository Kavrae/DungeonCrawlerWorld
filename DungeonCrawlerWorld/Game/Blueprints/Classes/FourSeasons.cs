namespace Game.Blueprints.Classes;

/// <summary>The four element mages, and how the player who starts as one gains the others: a second on floor 6 in place of a subclass, a third on floor 9, the last on floor 12.</summary>
/// <remarks>
/// The class ids are written out here and read by the classes, never the other way round: each class's definition holds these
/// rules, so rules that read a class's own static id would run before it was set.
/// </remarks>
public static class FourSeasons
{
    public static readonly Guid IceMageId = new("c1a55e50-1ce0-4a6e-9b3d-000000000001");
    public static readonly Guid FireMageId = new("c1a55e50-1ce0-4a6e-9b3d-000000000002");
    public static readonly Guid EarthMageId = new("c1a55e50-1ce0-4a6e-9b3d-000000000003");
    public static readonly Guid WindMageId = new("c1a55e50-1ce0-4a6e-9b3d-000000000004");

    public static readonly IReadOnlyList<Guid> Elements = [IceMageId, FireMageId, EarthMageId, WindMageId];

    public static readonly IReadOnlyList<ClassAdvancementRule> Advancement =
    [
        new(6) { OffersSubclasses = true, Group = Elements },
        new(9) { Group = Elements, RequiredGroupHeld = 2 },
        new(12) { Group = Elements, RequiredGroupHeld = 3, IsAutomatic = true },
    ];
}
