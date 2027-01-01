using Engine.ECS.Systems;
using Game.Areas;
using Game.Floors;
using Game.Modules.Auras;
using Game.Modules.Class;
using Game.Modules.ProcessingTier;
using Game.Modules.Sight;
using Game.Spawning;
using Game.World;

namespace Game.Bootstrap;

/// <summary>The machinery a game session's bootstrap, streaming, admin tools and inspection work with, kept apart from what ordinary UI reads.</summary>
/// <remarks>A grouping for readability, not an access control.</remarks>
public sealed class GameSessionInternals(
    EntityFactory factory,
    SpawnRecordRebuilder spawnRecordRebuilder,
    EntityTeleporter teleporter,
    ProcessingTierResolver processingTierResolver,
    LocalTierRoster localTierRoster,
    FrameEventBuffer<EntityMovedEvent> movedEntities,
    AuraField auraField,
    UniqueEntityRoster uniqueEntities,
    Content.ContentCatalogLoader contentCatalogLoader,
    PlayerSight playerSight,
    LightPreview lightPreview,
    ClassGrants classGrants,
    FloorProgress floorProgress,
    ClassAdvancement classAdvancement,
    BuiltFloor? floor)
{
    /// <summary>The session's one spawn path.</summary>
    public EntityFactory Factory { get; } = factory;

    public CreatureSkeletons Skeletons { get; } = factory.Skeletons;

    /// <summary>Rebuilds a creature from its spawn record in a staging world, for inspecting one that is still a skeleton.</summary>
    public SpawnRecordRebuilder SpawnRecordRebuilder { get; } = spawnRecordRebuilder;

    public EntityTeleporter Teleporter { get; } = teleporter;

    public ProcessingTierResolver ProcessingTierResolver { get; } = processingTierResolver;

    public LocalTierRoster LocalTierRoster { get; } = localTierRoster;

    /// <summary>MovementSystem's confirmed moves this frame -- see GameModuleContext.MovedEntities.</summary>
    public FrameEventBuffer<EntityMovedEvent> MovedEntities { get; } = movedEntities;

    /// <summary>Where every aura reaches -- see GameModuleContext.AuraField. Bootstrap builds it once the floor is populated, so its terrain scan is a startup step rather than part of the first frame.</summary>
    public AuraField AuraField { get; } = auraField;

    /// <summary>Which unique blueprints live or were killed this session -- see GameModuleContext.UniqueEntities.</summary>
    public UniqueEntityRoster UniqueEntities { get; } = uniqueEntities;

    /// <summary>What loads a by-id session's actions and items into its catalogs, and counts the loads no plan named -- see GameModuleContext.ContentCatalogLoader.</summary>
    public Content.ContentCatalogLoader ContentCatalogLoader { get; } = contentCatalogLoader;

    /// <summary>What the player can see -- see GameModuleContext.PlayerSight. Admin Mode's sight is set on it (SightAdminCommands).</summary>
    public PlayerSight PlayerSight { get; } = playerSight;

    /// <summary>The session's light worked out over a rectangle a tool names, with no player: for a preview of a layout's light, never a session a player plays (LightPreview).</summary>
    public LightPreview LightPreview { get; } = lightPreview;

    /// <summary>Gives a live entity a class, and takes one back from the player -- see GameModuleContext.ClassGrants.</summary>
    public ClassGrants ClassGrants { get; } = classGrants;

    /// <summary>Which floor the player is on -- see GameModuleContext.FloorProgress.</summary>
    public FloorProgress FloorProgress { get; } = floorProgress;

    /// <summary>The classes the player may choose by reaching floors -- see GameModuleContext.ClassAdvancement.</summary>
    public ClassAdvancement ClassAdvancement { get; } = classAdvancement;

    /// <summary>What the session populates and streams its floor with; null for one built without a SessionFloor.</summary>
    public BuiltFloor? Floor { get; } = floor;
}
