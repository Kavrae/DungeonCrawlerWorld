using Engine.ECS.Properties;
using Game.Bootstrap;

namespace Game.Admin;

/// <summary>Every Admin Mode command, built once per session.</summary>
/// <remarks>Each tool here is a command set the Admin Mode context menu offers today and a future console can register the same way.</remarks>
/// <exception cref="InvalidOperationException">gameSession was built without a floor.</exception>
public sealed class AdminTools(GameSession gameSession)
{
    public BlueprintAdminCommands BlueprintAdminCommands { get; } = new(gameSession.Internals.Factory, gameSession.Catalogs.Definitions, gameSession.Internals.ClassGrants, gameSession.Internals.ClassAdvancement, gameSession.World);

    public FloorAdminCommands FloorAdminCommands { get; } = new(gameSession.Internals.FloorProgress);

    public ClassOfferAdminCommands ClassOfferAdminCommands { get; } = new(gameSession.Internals.ClassAdvancement, gameSession.Catalogs.Definitions, gameSession.World);

    public LootboxAdminCommands LootboxAdminCommands { get; } = new(gameSession.EcsContext.ComponentManager, gameSession.Catalogs.LootboxCatalog, gameSession.EcsContext.EventBus);

    public NeighborhoodAdminCommands NeighborhoodAdminCommands { get; } = new(gameSession.Internals.Floor?.Streamer ?? throw new InvalidOperationException("Admin Mode's commands need a session built with a floor."));

    public TeleportAdminCommands TeleportAdminCommands { get; } = new(gameSession.Internals.Teleporter, gameSession.World);

    public StructureAdminCommands StructureAdminCommands { get; } = new(gameSession.World);

    /// <summary>Admin Mode's sight: the player sees everything while Admin Mode is on.</summary>
    public SightAdminCommands SightAdminCommands { get; } = new(gameSession.Internals.PlayerSight);

    /// <summary>Admin Mode's edits of one entity's component properties through their tables, kept so each can be reverted. Between frames only; never gameplay.</summary>
    /// <remarks>An edit of an ability score's base recomputes the entity's ability score totals, the one value a component caches from others (ComponentPropertyEditCaches).</remarks>
    public ComponentPropertyEdits ComponentPropertyEdits { get; } = ComponentPropertyEditCaches.For(gameSession);
}
