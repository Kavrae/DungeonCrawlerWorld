using Engine.Bootstrap;
using Engine.Content;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Settings;
using Engine.Tags;
using Engine.Tiles;
using Game.Areas;
using Game.Blueprints;
using Game.Blueprints.Objects;
using Game.Content;
using Game.Effects;
using Game.Modules.Achievements;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.StatusEffects;
using Game.Spawning;
using Game.World;

namespace Game.Modules;

/// <summary>Everything a module's Configure and RegisterBehavior can reach, shared across every module in one build.</summary>
/// <remarks>
/// Built once every component is registered and before any module is configured, so every member is
/// complete from construction: the objects that read pools are given them here. That makes the context
/// depend on the pools of <see cref="FoundationModuleIds"/>, which every build therefore contains.
/// </remarks>
public sealed class GameModuleContext
{
    /// <summary>The modules whose pools the context itself is built from: transforms and occupancy (Core), processing tiers (ProcessingTier) and spawn records (Blueprints).</summary>
    public static IReadOnlyList<Guid> FoundationModuleIds { get; } = [CoreModule.ModuleId, ProcessingTierModule.ModuleId, BlueprintsModule.ModuleId];

    /// <param name="services">What the engine created for this build.</param>
    /// <param name="world">The build's World, over the pools of services.ComponentManager.</param>
    /// <param name="crawlerNumbers">The session's crawler numbers; null for a build that spawns no crawlers.</param>
    /// <param name="content">The content layers the build reads its actions, items, auras and areas from (Content).</param>
    /// <param name="sessionSeed">The seed every random stream of the build is derived from (RandomStreams).</param>
    /// <param name="collectsContentFailures">For a tool's build (the IDE): content that fails to load or check is left out and kept in ContentFailures instead of stopping the build. Only the content checks that can leave a record out (the content's records, areas) do; the rest still throw.</param>
    /// <param name="loadsContentById">For a game's session: actions and items are loaded into the catalogs the first time they are asked for (ContentCatalogLoader), not all registered in Configure. Never with collectsContentFailures: a tool reads everything.</param>
    public GameModuleContext(
        EcsBuildServices services,
        World.World world,
        ContentLayers content,
        int sessionSeed,
        UniqueNumberAllocator? crawlerNumbers = null,
        bool collectsContentFailures = false,
        bool loadsContentById = false)
    {
        if (loadsContentById && collectsContentFailures)
        {
            throw new ArgumentException("A tool's build reads all of its content; it can't load it by id.", nameof(loadsContentById));
        }

        _contentLayers = content;
        LoadsContentById = loadsContentById;
        var componentManager = services.ComponentManager;
        var entityManager = services.EntityManager;
        var eventBus = services.EventBus;

        MapQuery = world;
        OccupiedCells = world;
        PlayerQuery = world;
        SightBlockers = world;
        EntityMoveSync = new WorldEventSync(world);
        ComponentManager = componentManager;
        EntityManager = entityManager;
        EventBus = eventBus;
        Settings = services.Declarations.Settings;
        GameplayTags = services.Declarations.Tags;
        ContentTypes = services.Declarations.ContentTypes;
        RandomStreams = new RandomStreams(sessionSeed);
        CollectsContentFailures = collectsContentFailures;
        EntityKeys = services.EntityKeys;
        SimulationClock = services.Clock;
        Terrain = world.Terrain;
        Immunities = new ImmunityCatalog(() => Content.Immunities.Select(record => record.Value), () => Content.ImmunityRedirects);
        AuraField = new AuraField(world, world, Terrain, Auras, eventBus);
        var tiers = componentManager.GetDirectPool<ProcessingTierComponent>();
        var transforms = componentManager.GetDirectPool<TransformComponent>();

        SimulationScope = new SimulationScope(new ProcessingTierQuery(tiers).IsSimulated);
        EntityNaming = EntityNaming.For(componentManager, Definitions, Items);
        AuraPulses = new AuraPulseSources(componentManager, EntityKeys, EntityNaming, world, world, Auras, SimulationScope);

        ProcessingTierResolver = new ProcessingTierResolver(tiers, transforms, ProcessingTierEvents);

        // Every placement through World gets a correct tier without its caller having to ask -- the
        // catch-all behind ProcessingTierResolver.CreateEntityAt. See that class's own remarks.
        world.EntityPlaced += ProcessingTierResolver.EnsureTiered;

        ContentCatalogLoader = new ContentCatalogLoader(() => Content, Actions, Items, Auras, () => new ContentChecks(GameplayTags, ContentTypes.TextColorNames, Auras, Terrain, StatusEffectAppliers, Immunities, spriteExists: Content.HasSprite), failure => ReportContentFailures([failure]));

        NpcDecisions = new Modules.NpcBehavior.NpcDecisionState(Definitions);
        Light = new Modules.Sight.LightField(componentManager, world, world, Terrain, Auras, AuraField, AuraPulses, MovedEntities, SimulationScope, eventBus);
        PlayerSight = new Modules.Sight.PlayerSight(PlayerQuery, transforms, world, world, Light);
        LayerSenses = new Modules.Sight.LayerSenses(componentManager.GetMultiPool<Modules.Sight.Components.LayerSenseComponent>(), transforms, PlayerSight);
        PathFixtureChanges = new Modules.Movement.Pathing.PathFixtureChanges(world);
        Lootboxes = new LootboxCatalog(Items);
        Items.AddDefinitionSource(Lootboxes);
        LootboxOpener = new LootboxOpener(componentManager, Lootboxes, Items, RandomStreams.SeedFor(LootboxOpener.RandomStream));

        FloatingTextFeed = new FloatingTextFeed(eventBus, tiers, transforms);
        EntityFactory = new EntityFactory(Definitions, Auras, Immunities, Actions, Items, world, entityManager, componentManager, MovedEntities, SimulationClock, ProcessingTierEvents, ProcessingTierResolver, crawlerNumbers, RandomStreams.SeedFor(EntityFactory.RuntimeSeedStream), loadsContentById ? ContentCatalogLoader : null);
        _teleporter = new Lazy<EntityTeleporter>(() => new EntityTeleporter(world, transforms, EntityFactory.SpawnMoves, eventBus, EntityFactory.Skeletons, componentManager.GetPackedPool<Modules.Movement.Components.MovementComponent>(), componentManager.GetPackedPool<PendingWindupComponent>()));
        _effectServices = new Lazy<EffectServices>(() => EffectServices.For(componentManager, EntityKeys, eventBus, RandomStreams.Get(EffectServices.RandomStream), PlayerQuery, Definitions, EntityNaming, Actions, StatusEffectAppliers, Auras, Immunities, FloatingTextFeed,
            entityManager, world, Teleporter, EntityFactory.SizeChanges, InventoryStackExpansion, position => EntityFactory.Spawn(SpawnRequest.At(Definitions.GetId(AuraAnchor.Id), position))));
        FloorProgress = new Floors.FloorProgress(eventBus);
        _toggles = new Lazy<Toggles>(() => new Toggles(componentManager.GetMultiPool<ActiveToggleComponent>(), EffectServices));
        _classGrants = new Lazy<Modules.Class.ClassGrants>(() => new Modules.Class.ClassGrants(componentManager, eventBus, Definitions, EntityFactory, EffectServices.Actions, Toggles, PlayerQuery, FloorProgress, SimulationClock));
        _classAdvancement = new Lazy<Modules.Class.ClassAdvancement>(() => new Modules.Class.ClassAdvancement(componentManager, Definitions, ClassGrants, FloorProgress, PlayerQuery, eventBus, RandomStreams.Get(Modules.Class.ClassModule.KeptFeaturesRandomStream)));
        _targetResolution = new Lazy<TargetResolution>(() => TargetResolutionOver(world, pathsMeetOnlyWhatIsSeen: false));
        _playerAimResolution = new Lazy<TargetResolution>(() => TargetResolutionOver(new Modules.Sight.KnownWalls(world, world, PlayerSight, LayerSenses, PlayerQuery, transforms), pathsMeetOnlyWhatIsSeen: true));

        TargetResolution TargetResolutionOver(ISightBlockers walls, bool pathsMeetOnlyWhatIsSeen) =>
            new(world, walls, transforms, EntityKeys, EffectServices.DeadEntities, componentManager.GetMultiPool<NonBlockingComponent>(), EffectServices.AbilityScores, SimulationScope, PlayerSight, LayerSenses, pathsMeetOnlyWhatIsSeen);
    }

    private readonly Lazy<EntityTeleporter> _teleporter;

    private readonly Lazy<EffectServices> _effectServices;

    private readonly Lazy<Toggles> _toggles;

    private readonly Lazy<Modules.Class.ClassGrants> _classGrants;

    private readonly Lazy<Modules.Class.ClassAdvancement> _classAdvancement;

    private readonly Lazy<TargetResolution> _targetResolution;

    private readonly Lazy<TargetResolution> _playerAimResolution;

    public IMapQuery MapQuery { get; }

    /// <summary>Reads the occupied cells of a rectangle on one MapLayer.</summary>
    public IOccupiedCellQuery OccupiedCells { get; }

    /// <summary>What blocks sight on the map (World.BlocksSight), for a line-of-sight question outside targeting.</summary>
    public Engine.Tiles.ISightBlockers SightBlockers { get; }

    /// <summary>Who the player is, for everything that treats the player differently.</summary>
    public IPlayerQuery PlayerQuery { get; }

    /// <summary>Map-occupancy sync MovementModule wires into MovementSystem.</summary>
    public IEntityMoveSync EntityMoveSync { get; }

    public ComponentManager ComponentManager { get; }

    public EntityManager EntityManager { get; }

    public EventBus EventBus { get; }

    /// <summary>Every setting this build's modules declared, resolved.</summary>
    public SettingValues Settings { get; }

    /// <summary>Every gameplay tag this build's modules declared, and each one's display name.</summary>
    public GameplayTagRegistry GameplayTags { get; }

    /// <summary>Every content codec this build's modules registered -- what a manifest is read and written through.</summary>
    public ContentTypeRegistry ContentTypes { get; }

    /// <summary>The build's actions, items, auras and areas across its content layers, read through ContentTypes the first time a module asks (CoreActionsModule, CoreItemsModule and AreasModule, in Configure).</summary>
    /// <remarks>Each table is read when first asked for, so a build that never asks for one never reads it. A master or mod record that fails to load stops the build -- unless the build CollectsContentFailures, when it is left out -- and a save's is always left out.</remarks>
    public GameContent Content => _content ??= CollectsContentFailures
        ? GameContent.OpenCollectingFailures(_contentLayers, ContentTypes)
        : GameContent.Open(_contentLayers, ContentTypes);

    private readonly ContentLayers _contentLayers;

    private GameContent? _content;

    private readonly List<ContentFailure> _checkFailures = [];

    /// <summary>Whether actions and items are loaded as they are asked for (ContentCatalogLoader) rather than all registered in Configure -- see the constructor.</summary>
    public bool LoadsContentById { get; }

    /// <summary>What loads actions and items into the catalogs in a build that LoadsContentById: CoreActionsModule and CoreItemsModule hand it the catalogs, the entity factory loads a plan's content ahead through it.</summary>
    public ContentCatalogLoader ContentCatalogLoader { get; }

    /// <summary>Whether content that fails is left out and reported in ContentFailures rather than stopping the build -- see the constructor.</summary>
    public bool CollectsContentFailures { get; }

    /// <summary>What the build left out of its content: in a build that CollectsContentFailures, the manifest records that didn't load, then those its checks refused; in any other, a save's records that didn't load.</summary>
    public IReadOnlyList<ContentFailure> ContentFailures => [.. _content?.Failures ?? [], .. _checkFailures];

    /// <summary>A content check refused a record it left out of a build that CollectsContentFailures.</summary>
    public void ReportContentFailures(IEnumerable<ContentFailure> failures) => _checkFailures.AddRange(failures);

    /// <summary>The build's random streams: every gameplay roll draws from its own module's stream, so a roll in one never shifts another. Never read by world generation.</summary>
    public RandomStreams RandomStreams { get; }

    /// <summary>
    /// Filled during Configure by every effect module -- see StatusEffectApplierRegistry's own doc
    /// comment for why registering here (during Configure) rather than in RegisterBehavior is what makes
    /// ordering safe.
    /// </summary>
    public StatusEffectApplierRegistry StatusEffectAppliers { get; } = new();

    /// <summary>Every aura definition, filled during Configure by whichever module owns each aura -- same reasoning as StatusEffectAppliers above.</summary>
    public AuraCatalog Auras { get; } = new();

    /// <summary>Every immunity the content holds, read whole the first time it is asked for.</summary>
    public ImmunityCatalog Immunities { get; }

    /// <summary>Where every aura reaches, for the aura system to apply and the map to draw the glow from. Follows the map's terrain itself; AurasModule's system puts entity sources into it.</summary>
    public AuraField AuraField { get; }

    /// <summary>What every entity of the build is called and how it describes itself: the one a source is credited through (ActionSource.FromEntity) and Presentation reads.</summary>
    public EntityNaming EntityNaming { get; }

    /// <summary>The aura sources that pulse rather than sit in the AuraField: every source on an entity that can move (IMPLEMENTATION-NOTES "Aura scaling").</summary>
    public AuraPulseSources AuraPulses { get; }

    /// <summary>Filled during Configure -- same reasoning as StatusEffectAppliers above.</summary>
    public StatusEffectDisplayRegistry StatusEffectDisplays { get; } = new();

    /// <summary>Filled during Configure -- same reasoning as StatusEffectAppliers above.</summary>
    public ActionCatalog Actions { get; } = new();

    /// <summary>Filled during Configure -- same reasoning as Actions above; a mod could register its own achievements the same way a mod could register its own actions.</summary>
    public AchievementCatalog Achievements { get; } = new();

    /// <summary>Every area, palette and fixed placement, filled during Configure by AreasModule -- same reasoning as Actions above.</summary>
    public AreaCatalog Areas { get; } = new();

    /// <summary>Which unique blueprints live or were killed this session -- see UniqueEntityRoster; the build reports deaths and destructions to it.</summary>
    public UniqueEntityRoster UniqueEntities { get; } = new();

    /// <summary>Filled during Configure -- same reasoning as Actions/Achievements above; a mod could register its own items the same way.</summary>
    public ItemCatalog Items { get; } = new();

    /// <summary>Every loot box type, filled during Configure, and the item definition of each type and rarity once it has been granted.</summary>
    public LootboxCatalog Lootboxes { get; }

    /// <summary>Opens an entity's loot boxes, drawing from its own sequence (LootboxOpener.RandomStream).</summary>
    public LootboxOpener LootboxOpener { get; }

    /// <summary>MovementSystem's confirmed moves this frame, shared with TerrainContactSystem/AuraSystem so they can react without a per-move EventBus dispatch -- see FrameEventBuffer's own doc comment.</summary>
    public FrameEventBuffer<EntityMovedEvent> MovedEntities { get; } = new();

    /// <summary>Every tier change, for any module to subscribe to -- see ProcessingTierEvents' own doc comment.</summary>
    public ProcessingTierEvents ProcessingTierEvents { get; } = new();

    /// <summary>The single place an entity's tier is decided and written -- see ProcessingTierResolver's own doc comment.</summary>
    /// <remarks>Shared here, rather than owned privately by ProcessingTierSystem, because the spawn sequence needs it before the first system update: it sets the reference position ahead of population and creates entities through it so they are born correctly tiered.</remarks>
    public ProcessingTierResolver ProcessingTierResolver { get; }

    /// <summary>The simulation's "now", for anything a module builds that reads a FrameDeadline outside a system's own Update.</summary>
    /// <remarks>The build's own clock, the one its SystemManager advances.</remarks>
    public SimulationClock SimulationClock { get; }

    /// <summary>Which entities are simulated, for every timer wheel a module builds: an entity is simulated while its processing tier is below ProcessingTierDivisors.SimulatedTierCount -- see SimulationScope.</summary>
    /// <remarks>
    /// An entity with no ProcessingTierComponent counts as simulated. That is the opposite of the
    /// stripe sets' fail-open-to-Beyond, deliberately: a stripe set visiting an untiered entity rarely
    /// costs only staleness, while a timer wheel skipping one would stop its timers outright, and
    /// the entities that go untiered (never placed on the map) are exactly the ones nothing would
    /// ever resume.
    /// </remarks>
    public SimulationScope SimulationScope { get; }

    /// <summary>Where anything that happens to an entity publishes the floating text shown above it.</summary>
    public FloatingTextFeed FloatingTextFeed { get; }

    /// <summary>The pools and services every effect entry works with, for anything that applies effects: an action, an item, a terrain contact, an aura.</summary>
    /// <remarks>
    /// Made on first use, from pools other modules register (health, stat modifiers, ability scores,
    /// mana, death, auras, actions), so a build without those modules can still be made as long as
    /// nothing in it applies effects. A module that reads this declares those modules in Requires.
    /// </remarks>
    public EffectServices EffectServices => _effectServices.Value;

    /// <summary>Moves an entity straight to another cell, a map layer up or down included.</summary>
    /// <remarks>Made on first use, like EffectServices, which holds it.</remarks>
    public EntityTeleporter Teleporter => _teleporter.Value;

    /// <summary>What resolves a windup Actions doesn't resolve itself (an item's), filled during RegisterBehavior by the feature that owns it.</summary>
    public WindupResolvers WindupResolvers { get; } = new();

    /// <summary>What puts a toggle item lit in Ground mode down on its holder's tile, registered during RegisterBehavior by the feature that owns dropping.</summary>
    public ToggleItemGroundPlacement ToggleItemGroundPlacement { get; } = new();

    /// <summary>What grows the inventory of anything but the player a Hotkey Expansion Potion reaches, registered during RegisterBehavior by the feature that owns inventories.</summary>
    public InventoryStackExpansion InventoryStackExpansion { get; } = new();

    /// <summary>Switches an entity's toggles on and off, for every feature that owns a kind of toggle (an action, an item).</summary>
    /// <remarks>Made on first use, like EffectServices, which it applies effects through: a module that reads this lists EffectServices.RequiredModuleIds in Requires.</remarks>
    public Toggles Toggles => _toggles.Value;

    /// <summary>Gives a live entity a class, and takes one back from the player, with everything the class brings.</summary>
    /// <remarks>Made on first use, like Toggles: a module that reads this lists EffectServices.RequiredModuleIds in Requires.</remarks>
    public Modules.Class.ClassGrants ClassGrants => _classGrants.Value;

    /// <summary>Which floor the player is on.</summary>
    public Floors.FloorProgress FloorProgress { get; }

    /// <summary>The classes the player may choose, and gains, by reaching floors.</summary>
    /// <remarks>Made on first use, like ClassGrants, which it grants through.</remarks>
    public Modules.Class.ClassAdvancement ClassAdvancement => _classAdvancement.Value;

    /// <summary>Turns a caster's TargetSelection into the tiles an activation lands on, for every activation, windup, NPC choice and preview.</summary>
    /// <remarks>Made on first use, like Toggles: a module that reads this lists EffectServices.RequiredModuleIds in Requires.</remarks>
    public TargetResolution TargetResolution => _targetResolution.Value;

    /// <summary>TargetResolution over the walls the player knows of (KnownWalls) and the entities they see: what their aim is shown and chosen with before a confirm, never what lands.</summary>
    public TargetResolution PlayerAimResolution => _playerAimResolution.Value;

    /// <summary>The stable key table every entity is issued into -- the EntityManager's own.</summary>
    public EntityKeys EntityKeys { get; }

    /// <summary>Every terrain definition, filled during Configure -- same reasoning as StatusEffectAppliers above. A mod registers its own terrain here, or replaces a built-in by registering its key.</summary>
    public Terrain.TerrainRegistry Terrain { get; }

    public BlueprintRegistry Definitions { get; } = new();

    /// <summary>The build's NPC decisions: the behaviors registered, the sets blueprints resolve to, the decision counters and the inspected entity's trace.</summary>
    public Modules.NpcBehavior.NpcDecisionState NpcDecisions { get; }

    /// <summary>What the player can see now and has seen this session, kept up to date by SightModule's system.</summary>
    public Modules.Sight.PlayerSight PlayerSight { get; }

    /// <summary>What an entity can tell of the map layer next to its own.</summary>
    public Modules.Sight.LayerSenses LayerSenses { get; }

    /// <summary>The build's count of fixtures placed and gone, which a walker re-searches by; MovementModule counts it.</summary>
    public Modules.Movement.Pathing.PathFixtureChanges PathFixtureChanges { get; }

    /// <summary>How lit the tiles in the player's view are: every light-emitting aura reaching them, added up (PlayerSight reads it).</summary>
    public Modules.Sight.LightField Light { get; }

    /// <summary>Every behavior an NPC can be granted: a module registers its own, or replaces a built-in by Guid, in Configure.</summary>
    public Engine.Decisions.BehaviorCatalog<Modules.NpcBehavior.NpcDecisionContext> NpcBehaviors => NpcDecisions.Behaviors;

    /// <summary>The build's one spawn path -- for a system or action that spawns an entity or applies a blueprint to one at runtime.</summary>
    /// <remarks>Spawn only once the build is complete: blueprints are resolved after every module's Configure.</remarks>
    public EntityFactory EntityFactory { get; }
}
