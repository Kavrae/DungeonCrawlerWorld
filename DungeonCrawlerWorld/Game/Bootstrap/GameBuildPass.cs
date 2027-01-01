using Engine.Bootstrap;
using Engine.Content;
using Engine.Diagnostics;
using Engine.ECS.Context;
using Engine.Math;
using Engine.Modules;
using Engine.Settings;
using Game.Areas;
using Game.Content;
using Game.Floors;
using Game.Modules.Immunity;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Spawning;
using Game.Tags;
using Game.Terrain;
using Game.World;

namespace Game.Bootstrap;

/// <summary>One complete, self-contained build of the game's modules: fresh module instances, its own World over its own Map, and its own EventBus, entity keys and gameModuleContext.</summary>
/// <remarks>
/// Every build goes through here -- the real session, the SpawnRecordRebuilder staging world, each mod's dry run and
/// a test's few modules -- so nothing one build creates is reachable from another, and none depends on running in a
/// particular order relative to the others. EcsBuilder runs the phases; this supplies the game's context and checks.
/// </remarks>
public static class GameBuildPass
{
    /// <summary>A bounded map with one tile per layer, for a build that never places anything: a mod's dry run, or the staging world.</summary>
    public static Map CreatePlaceholderMap() => new(new Vector3Int(1, 1, Enum.GetValues<MapLayer>().Length));

    /// <summary>Builds builtInModules with mods combined into them (a mod replaces the built-in sharing its Id), over map, with everything a game session reads.</summary>
    /// <param name="content">The content layers the build reads -- master, then mods, then a save (GameModuleContext.Content).</param>
    /// <param name="sessionSeed">The seed every random stream of the build is derived from (GameModuleContext.RandomStreams); a build that is never played passes 0.</param>
    /// <param name="crawlerNumbers">The numbers a crawler draws when first built; null for a build that never builds one.</param>
    /// <param name="collectsContentFailures">A tool's build: content that fails is left out and reported in GameModuleContext.ContentFailures instead of stopping the build.</param>
    /// <param name="loadsContentById">Actions and items are loaded as they are asked for (GameModuleContext.LoadsContentById) -- a game's session.</param>
    /// <param name="floor">The floor the session streams; null for a session that streams nothing.</param>
    /// <exception cref="ArgumentException">floor's records were made for another session seed.</exception>
    public static GameBuildPassResult Run(
        IReadOnlyList<ModuleFactory<GameModuleContext>> builtInModules,
        IReadOnlyList<ModuleFactory<GameModuleContext>> mods,
        Map map,
        ContentLayers content,
        int sessionSeed,
        IReadOnlyList<ISettingsSource> settingsSources,
        int initialEntityCapacity,
        int initialComponentCapacity,
        UniqueNumberAllocator? crawlerNumbers = null,
        bool collectsContentFailures = false,
        bool loadsContentById = false,
        SessionFloor? floor = null)
    {
        if (floor is not null && floor.Records.WorldSeed != sessionSeed)
        {
            throw new ArgumentException($"The floor's records were made for seed {floor.Records.WorldSeed}, not the session's {sessionSeed}.", nameof(floor));
        }

        var build = BuildModules(builtInModules, mods, map, content, sessionSeed, settingsSources, initialEntityCapacity, initialComponentCapacity, crawlerNumbers, collectsContentFailures: collectsContentFailures, loadsContentById: loadsContentById);
        var ecsContext = build.EcsContext;
        var context = build.Context;
        var componentManager = ecsContext.ComponentManager;

        var localTierRoster = new LocalTierRoster(componentManager.GetPackedPool<Modules.NpcBehavior.Components.NpcDecisionComponent>(), componentManager.GetDirectPool<ProcessingTierComponent>(), context.ProcessingTierEvents);

        RegisterDiagnostics(ecsContext, context.EntityFactory.Skeletons, localTierRoster, context.ProcessingTierResolver, context.AuraField, context.AuraPulses);
        RegisterDecisionGauges(ecsContext, context.NpcDecisions);
        if (loadsContentById)
        {
            RegisterContentGauges(ecsContext, context.Content, context.ContentCatalogLoader);
        }

        var builtFloor = floor is null ? null : BuildFloor(floor, ecsContext, build.World, context);

        return new GameBuildPassResult(ecsContext, build.World, context, build.Modules, build.Declarations, localTierRoster, builtFloor);
    }

    /// <summary>Makes the floor's map builder and streamer, and registers the streamer and its gauges.</summary>
    /// <remarks>Part of a whole session only: the streamer listens to the window from its constructor, so a build that is never simulated has none.</remarks>
    private static BuiltFloor BuildFloor(SessionFloor floor, EcsContext ecsContext, World.World world, GameModuleContext context)
    {
        var mapBuilder = new TestMapBuilder(ecsContext.EntityManager, context.EntityFactory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);
        var streamer = new NeighborhoodStreamer(world, ecsContext.EntityManager, ecsContext.ComponentManager.GetDirectPool<TransformComponent>(), ecsContext.EventBus, context.ProcessingTierResolver, floor.Records, mapBuilder, context.EntityFactory.Skeletons, floor.StreamingBudgetPerFrame, floor.StreamingStartDelayFrames);
        ecsContext.SystemManager.RegisterAtFrameStart(streamer, GameFrameStartOrder.NeighborhoodStreaming);
        RegisterStreamerGauges(ecsContext.Gauges, streamer);
        return new BuiltFloor(floor.Records, mapBuilder, streamer);
    }

    /// <summary>Builds modules with mods combined into them over map: the game's context, its checks on what the modules configured, and the wiring every build needs.</summary>
    /// <remarks>
    /// The module build without what only a whole game session reads (Run's roster and diagnostics), so it serves a
    /// module set that isn't a whole game -- a test of a few modules -- under the same clock, tier policy and wiring as
    /// the game, and every build that is never simulated: a mod's trial and the staging world (purpose). modules must
    /// still contain every one of GameModuleContext.FoundationModuleIds.
    /// </remarks>
    /// <param name="content">The content layers the build reads (GameModuleContext.Content).</param>
    /// <param name="purpose">What the build is for; a Trial or Staging build can never begin a session.</param>
    /// <param name="loadsContentById">Actions and items are loaded as they are asked for (GameModuleContext.LoadsContentById).</param>
    /// <exception cref="InvalidOperationException">modules lacks a foundation module, or fails EcsBuilder's own checks or the content checks.</exception>
    public static GameModuleBuild BuildModules(
        IReadOnlyList<ModuleFactory<GameModuleContext>> modules,
        IReadOnlyList<ModuleFactory<GameModuleContext>> mods,
        Map map,
        ContentLayers content,
        int sessionSeed,
        IReadOnlyList<ISettingsSource> settingsSources,
        int initialEntityCapacity,
        int initialComponentCapacity,
        UniqueNumberAllocator? crawlerNumbers = null,
        EcsBuildPurpose purpose = EcsBuildPurpose.Session,
        bool collectsContentFailures = false,
        bool loadsContentById = false)
    {
        World.World? world = null;

        var build = EcsBuilder.Build(new EcsBuildRequest<GameModuleContext>
        {
            Purpose = purpose,
            Modules = modules,
            Mods = mods,
            SettingsSources = settingsSources,
            FramesPerSecond = GameFrameRate.FramesPerSecond,
            InitialEntityCapacity = initialEntityCapacity,
            InitialComponentCapacity = initialComponentCapacity,
            RequiredModuleIds = GameModuleContext.FoundationModuleIds,
            SimulatedTierCount = ProcessingTierDivisors.SimulatedTierCount,
            CreateContext = services =>
            {
                world = CreateWorld(services, map);
                return new GameModuleContext(services, world, content, sessionSeed, crawlerNumbers, collectsContentFailures, loadsContentById);
            },
            AfterConfigure = CheckConfiguredContent,
            AfterBehavior = (context, ecsContext) => WireBuild(context, ecsContext, world!),
        });

        return new GameModuleBuild(build.EcsContext, world!, build.Context, build.Modules, build.Declarations);
    }

    private static World.World CreateWorld(EcsBuildServices services, Map map)
    {
        var componentManager = services.ComponentManager;
        return new World.World(
            map,
            componentManager.GetMultiPool<NonBlockingComponent>(),
            componentManager.GetMultiPool<ForceBlockingComponent>(),
            services.EventBus,
            services.EntityKeys,
            new TerrainRegistry());
    }

    /// <summary>Resolves the blueprint definitions the modules registered, registers the auras their content names, and checks every definition against the content rules (ContentChecks), that its areas are sound and that its Redirects table reads (kept, not yet applied).</summary>
    private static void CheckConfiguredContent(GameModuleContext context)
    {
        // Resolved now, so a broken include fails the load (or a mod's dry run) rather than its first spawn.
        using (EngineHooks.DiagnosticScope("ResolveBlueprints"))
        {
            context.Definitions.ResolveAll();
        }

        if (context.LoadsContentById)
        {
            context.ContentCatalogLoader.LoadSaveLayers();
            context.ContentCatalogLoader.LoadCoreActions();
        }

        if (context.ContentTypes.TryGetValueCodec(typeof(AuraDefinition), out _))
        {
            AuraContentRegistration.RegisterAll(context);
        }

        ContentTagValidation.EnsureCodeTagsDeclared(context);
        DefinitionContentValidation.EnsureValid(context);
        SpriteReferenceValidation.EnsureHeld(context);
        ImmunityContentValidation.EnsureBlueprintsValid(context);
        AreaContentValidation.EnsureValid(context);
        _ = context.Content.Redirects;
    }

    /// <summary>The game's own systems and handlers, once every module's are registered.</summary>
    private static void WireBuild(GameModuleContext context, EcsContext ecsContext, World.World world)
    {
        var factory = context.EntityFactory;

        ecsContext.SystemManager.RegisterAtFrameStart(factory.SpawnMoves, GameFrameStartOrder.SpawnMoves);
        SkeletonAccessGuard.Install(ecsContext.ComponentManager, new SkeletonAccessGuard(factory.Skeletons, ecsContext.SystemManager));

        WireEntityDestruction(context, ecsContext, world);
        WireSimulationResume(context);
    }

    /// <summary>Gives diagnostics the skeleton/built split of living entities and the gauges for creature and tier counts and aura storage.</summary>
    private static void RegisterDiagnostics(EcsContext ecsContext, CreatureSkeletons skeletons, LocalTierRoster localTierRoster, ProcessingTierResolver tierResolver, AuraField auraField, AuraPulseSources auraPulses)
    {
        var entityManager = ecsContext.EntityManager;
        int CountBuiltEntities() => entityManager.LivingEntityCount - skeletons.Count;

        var relationships = ecsContext.ComponentManager.Relationships;
        ecsContext.EntityPopulations = new EntityPopulationPolicy("Built", CountBuiltEntities, componentType => EntityFactory.SkeletonComponentTypes.Contains(componentType) || relationships.IsRelationshipComponentType(componentType));
        ecsContext.Gauges.Register("Entities", "Built", GaugeKind.Level, () => CountBuiltEntities());
        ecsContext.Gauges.Register("Creatures", "Skeletons", GaugeKind.Level, () => skeletons.Count);
        ecsContext.Gauges.Register("ProcessingTier", "Local", GaugeKind.Level, () => localTierRoster.Count);
        ecsContext.Gauges.Register("ProcessingTier", "PendingTransitionNeighborhoods", GaugeKind.Level, () => tierResolver.Transitions.PendingNeighborhoodCount);
        ecsContext.Gauges.Register("Auras", "TotalsChunks", GaugeKind.Level, () => auraField.TotalsChunkCount);
        ecsContext.Gauges.Register("Auras", "TotalsBytes", GaugeKind.Level, () => auraField.TotalsAllocatedBytes);
        var auraSources = ecsContext.ComponentManager.GetMultiPool<Modules.Auras.Components.AuraSourceComponent>();
        var auraExposures = ecsContext.ComponentManager.GetMultiPool<Modules.Auras.Components.AuraExposureComponent>();
        ecsContext.Gauges.Register("Auras", "Sources", GaugeKind.Level, () => auraSources.Count);
        ecsContext.Gauges.Register("Auras", "Exposures", GaugeKind.Level, () => auraExposures.Count);
        ecsContext.Gauges.Register("Auras", "Pulses", GaugeKind.Cumulative, () => auraPulses.Pulses);
        ecsContext.Gauges.Register("Auras", "PulseRecords", GaugeKind.Cumulative, () => auraPulses.RecordsWritten);
    }

    private static void RegisterStreamerGauges(GaugeRegistry gauges, NeighborhoodStreamer streamer)
    {
        const string streamerGroupName = nameof(NeighborhoodStreamer);
        gauges.Register(streamerGroupName, "LoadJobs", GaugeKind.Level, () => streamer.LoadJobCount);
        gauges.Register(streamerGroupName, "UnloadJobs", GaugeKind.Level, () => streamer.UnloadJobCount);
        gauges.Register(streamerGroupName, "RegenerateJobs", GaugeKind.Level, () => streamer.RegenerateJobCount);
        gauges.Register(streamerGroupName, "PlansAwaitingStart", GaugeKind.Level, () => streamer.PlansAwaitingStartCount);
        gauges.Register(streamerGroupName, "PlansRunning", GaugeKind.Level, () => streamer.PlansRunningCount);
        gauges.Register(streamerGroupName, "PlansReady", GaugeKind.Level, () => streamer.PlansReadyCount);
        gauges.Register(streamerGroupName, "BudgetUnitsSpent", GaugeKind.Cumulative, () => streamer.TotalBudgetUnitsSpent);
        gauges.Register(streamerGroupName, "EntitiesSpawned", GaugeKind.Cumulative, () => streamer.TotalEntitiesSpawned);
        gauges.Register(streamerGroupName, "EntitiesDestroyed", GaugeKind.Cumulative, () => streamer.TotalEntitiesDestroyed);
    }

    /// <summary>The decision system's counters: decisions made and commitments started, per frame.</summary>
    private static void RegisterDecisionGauges(EcsContext ecsContext, Modules.NpcBehavior.NpcDecisionState decisions)
    {
        ecsContext.Gauges.Register("NpcBehavior", "Decisions", GaugeKind.Cumulative, () => decisions.Decisions);
        ecsContext.Gauges.Register("NpcBehavior", "CommitmentsStarted", GaugeKind.Cumulative, () => decisions.CommitmentsStarted);
    }

    /// <summary>Gives diagnostics how many actions, items and auras a by-id session has decoded, and how many loads missed the plan -- decoded on the spot because no plan or startup kit named them.</summary>
    private static void RegisterContentGauges(EcsContext ecsContext, Content.GameContent content, Content.ContentCatalogLoader loader)
    {
        ecsContext.Gauges.Register("Content", "ActionsLoaded", GaugeKind.Level, () => content.ActionTable.LoadedCount);
        ecsContext.Gauges.Register("Content", "ItemsLoaded", GaugeKind.Level, () => content.ItemTable.LoadedCount);
        ecsContext.Gauges.Register("Content", "AurasLoaded", GaugeKind.Level, () => content.AuraTable.LoadedCount);
        ecsContext.Gauges.Register("Content", "MissedPlanLoads", GaugeKind.Cumulative, () => loader.MissedPlanLoads);
    }

    /// <summary>Whatever destroys an entity, the state Game keeps about it outside the component pools lets go: its map footprint, its tier bookkeeping and, for a unique, its place in the roster (which also hears of its death).</summary>
    /// <remarks>
    /// Registered after every module's handlers -- the factory's, which forgets a skeleton as it is destroyed, and Auras',
    /// whose source removal reads where the source last was -- so the footprint goes last and each of these sees an
    /// ordinary entity rather than a skeleton the access guard would stop it reading.
    /// </remarks>
    private static void WireEntityDestruction(GameModuleContext context, EcsContext ecsContext, World.World world)
    {
        var transforms = ecsContext.ComponentManager.GetDirectPool<TransformComponent>();
        var processingTierResolver = context.ProcessingTierResolver;
        var uniqueEntities = context.UniqueEntities;
        var npcDecisions = context.NpcDecisions;

        ecsContext.EventBus.Subscribe<EntityDiedEvent>(died => uniqueEntities.EntityDied(died.EntityId));
        ecsContext.EntityManager.EntityDestroying += entityId =>
        {
            using (var transform = transforms.TryWrite(entityId))
            {
                if (transform.Found)
                {
                    world.RemoveEntityFromMap(entityId, ref transform.Value);
                }
            }

            processingTierResolver.Forget(entityId);
            uniqueEntities.EntityDestroying(entityId);
            npcDecisions.Release(entityId);
        };
    }

    /// <summary>An entity resumes -- caught up over the span it spent frozen -- whenever a tier change lands it in a simulated tier.</summary>
    /// <remarks>Subscribed after every system, so every stripe set has seen the change before anything resumes.</remarks>
    private static void WireSimulationResume(GameModuleContext context)
    {
        var simulationScope = context.SimulationScope;
        context.ProcessingTierEvents.TierChanged += (entityId, tier) =>
        {
            if (ProcessingTierQuery.IsSimulatedTier(tier))
            {
                simulationScope.RaiseResumed(entityId);
            }
        };
    }
}

/// <summary>What GameBuildPass.BuildModules produced: the ECS, the World over the build's map, the gameModuleContext every module was configured with, the modules and what they declared.</summary>
/// <param name="Modules">This build's own module instances, in the order their phases ran.</param>
public sealed record GameModuleBuild(EcsContext EcsContext, World.World World, GameModuleContext Context, IReadOnlyList<IModule<GameModuleContext>> Modules, ModuleDeclarations Declarations);

/// <summary>Everything one GameBuildPass.Run produced.</summary>
/// <param name="Modules">This build's own module instances, in the order their phases ran.</param>
/// <param name="Declarations">Everything the modules declared, including the setting overrides that were rejected.</param>
/// <param name="LocalTierRoster">The build's Local-tier creatures that decide -- see LocalTierRoster.</param>
/// <param name="Floor">What the session populates and streams its floor with; null for one that streams nothing.</param>
public sealed record GameBuildPassResult(
    EcsContext EcsContext,
    World.World World,
    GameModuleContext Context,
    IReadOnlyList<IModule<GameModuleContext>> Modules,
    ModuleDeclarations Declarations,
    LocalTierRoster LocalTierRoster,
    BuiltFloor? Floor)
{
    public EntityFactory Factory => Context.EntityFactory;
}
