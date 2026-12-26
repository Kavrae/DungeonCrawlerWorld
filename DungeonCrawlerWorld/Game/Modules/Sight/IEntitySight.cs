namespace Game.Modules.Sight;

/// <summary>Whether one entity can see another, as the rules that act only on what is seen ask: Target mode's mark and which container takes a drop.</summary>
/// <remarks>
/// The player sees by their sight (PlayerSight, everything while Admin Mode's SightAdminCommands.SeesEverything is on);
/// anyone else sees everything, since NPCs ignore sight for now (TODO "Field of view and perception").
/// IMPLEMENTATION-NOTES "Field of view and darkness".
/// </remarks>
public interface IEntitySight
{
    /// <summary>Whether viewerEntityId can see entityId.</summary>
    bool Sees(int viewerEntityId, int entityId);
}

/// <summary>Every entity sees every other: a build or a test with no player's sight to ask.</summary>
public sealed class SeesEverything : IEntitySight
{
    public static readonly SeesEverything Instance = new();

    private SeesEverything()
    {
    }

    public bool Sees(int viewerEntityId, int entityId) => true;
}
