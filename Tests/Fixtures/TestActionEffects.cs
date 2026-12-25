using Engine.ECS.Components;
using Game.Modules.Immunity.Components;
using Game.Effects;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Blueprints;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Core.Components;
using Game.Modules.Mana.Components;
using Game.Modules.Movement.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.StatModifiers.Components;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.StatusEffects;
using Game.Spawning;
using Game.World;

namespace Tests.Fixtures;

/// <summary>Resolves an action, or builds an EffectContext, for a test that only cares about some of the pools involved, filling in the rest with EmptyPools.</summary>
internal static class TestActionEffects
{
    public static void Apply(
        ActionDefinition action,
        int sourceEntityId,
        IReadOnlyList<Vector3Int> targetTiles,
        IMapQuery mapQuery,
        PackedComponentPool<SimpleHealthComponent> health,
        EventBus eventBus,
        MathUtility mathUtility,
        IPlayerQuery? playerQuery,
        StatusEffectApplierRegistry statusEffectAppliers,
        ComponentManager componentManager,
        EntityKeys entityKeys,
        long now,
        MultiComponentPool<StatModifierComponent>? statModifiers = null,
        PackedComponentPool<DeadComponent>? deadEntities = null,
        PackedComponentPool<AbilityScoresComponent>? abilityScores = null,
        MultiComponentPool<AuraSourceComponent>? auraSources = null,
        AuraCatalog? auras = null,
        PackedComponentPool<HotkeyExpansionUnlockComponent>? hotkeyExpansionUnlocks = null,
        EntityBodyParts? bodyParts = null,
        PackedComponentPool<DodgingComponent>? dodgingEntities = null,
        ProcessingTierQuery? processingTiers = null,
        BlueprintRegistry? creatures = null,
        PackedComponentPool<ManaComponent>? mana = null,
        FloatingTextFeed? floatingTextFeed = null,
        ResolvedTargets resolved = default) =>
        ActivationEffectResolver.Apply(action, sourceEntityId, targetTiles, resolved,
            Services(componentManager, entityKeys, eventBus, mathUtility, health, playerQuery, statusEffectAppliers, statModifiers, deadEntities, abilityScores, mana, hotkeyExpansionUnlocks, auraSources, auras, bodyParts, creatures, floatingTextFeed),
            mapQuery, now,
            dodgingEntities ?? EmptyPools.Packed<DodgingComponent>(),
            processingTiers ?? EmptyPools.Tiers());

    public static EffectContext Context(
        int SourceEntityId,
        int TargetEntityId,
        PackedComponentPool<SimpleHealthComponent> Health,
        EventBus EventBus,
        MathUtility MathUtility,
        ComponentManager ComponentManager,
        EntityKeys EntityKeys,
        string ActivatorName,
        GameplayTagSet ActivatorTags,
        long Now,
        MultiComponentPool<StatModifierComponent>? StatModifiers = null,
        PackedComponentPool<AbilityScoresComponent>? AbilityScores = null,
        PackedComponentPool<ManaComponent>? Mana = null,
        PackedComponentPool<HotkeyExpansionUnlockComponent>? HotkeyExpansionUnlocks = null,
        StatusEffectApplierRegistry? StatusEffectAppliers = null,
        PackedComponentPool<DeadComponent>? DeadEntities = null,
        BlueprintRegistry? Definitions = null,
        MultiComponentPool<AuraSourceComponent>? AuraSources = null,
        AuraCatalog? Auras = null,
        EntityBodyParts? BodyParts = null,
        IPlayerQuery? PlayerQuery = null,
        float DurationScaleMultiplier = 1.0f,
        byte ChainDepth = 0,
        FloatingTextFeed? FloatingTextFeed = null) =>
        EffectContext.FromEntity(
            Services(ComponentManager, EntityKeys, EventBus, MathUtility, Health, PlayerQuery, StatusEffectAppliers, StatModifiers, DeadEntities, AbilityScores, Mana, HotkeyExpansionUnlocks, AuraSources, Auras, BodyParts, Definitions, FloatingTextFeed),
            SourceEntityId, TargetEntityId, TestActivatables.Action(ActivatorName, ActivatorTags), Now, DurationScaleMultiplier) with { ChainDepth = ChainDepth };

    /// <summary>The services every effect entry works with, over the pools a test names and EmptyPools for the rest.</summary>
    public static EffectServices Services(
        ComponentManager componentManager,
        EntityKeys entityKeys,
        EventBus eventBus,
        MathUtility mathUtility,
        PackedComponentPool<SimpleHealthComponent>? health = null,
        IPlayerQuery? playerQuery = null,
        StatusEffectApplierRegistry? statusEffectAppliers = null,
        MultiComponentPool<StatModifierComponent>? statModifiers = null,
        PackedComponentPool<DeadComponent>? deadEntities = null,
        PackedComponentPool<AbilityScoresComponent>? abilityScores = null,
        PackedComponentPool<ManaComponent>? mana = null,
        PackedComponentPool<HotkeyExpansionUnlockComponent>? hotkeyExpansionUnlocks = null,
        MultiComponentPool<AuraSourceComponent>? auraSources = null,
        AuraCatalog? auras = null,
        EntityBodyParts? bodyParts = null,
        BlueprintRegistry? definitions = null,
        FloatingTextFeed? floatingTextFeed = null,
        Game.World.World? world = null,
        ActionCatalog? actions = null)
    {
        var sources = TestAuras.Sources(auraSources, eventBus, auras);
        var blueprints = definitions ?? new BlueprintRegistry();
        var effectWorld = world ?? TestWorlds.Create(Game.Bootstrap.GameBuildPass.CreatePlaceholderMap(), eventBus: eventBus, entityKeys: entityKeys);
        var actionCatalog = actions ?? new ActionCatalog();
        var entityActions = new EntityActions(
            actionCatalog,
            blueprints,
            componentManager.IsRegistered<ActionInstanceComponent>() ? componentManager.GetMultiPool<ActionInstanceComponent>() : EmptyPools.Multi<ActionInstanceComponent>(),
            EmptyPools.Multi<ActionCooldownComponent>(),
            EmptyPools.Direct<SpawnRecordComponent>(),
            EmptyPools.Multi<AppliedBlueprintComponent>());
        return new(
            componentManager,
            entityKeys,
            eventBus,
            mathUtility,
            playerQuery ?? TestPlayerQuery.NoPlayer,
            blueprints,
            EntityNaming.For(componentManager, blueprints, new ItemCatalog()),
            health ?? EmptyPools.Packed<SimpleHealthComponent>(),
            bodyParts ?? EmptyPools.BodyParts(),
            deadEntities ?? EmptyPools.Packed<DeadComponent>(),
            EmptyPools.DamageLedger(deadEntities),
            statModifiers ?? EmptyPools.Multi<StatModifierComponent>(),
            abilityScores ?? EmptyPools.Packed<AbilityScoresComponent>(),
            mana ?? EmptyPools.Packed<ManaComponent>(),
            hotkeyExpansionUnlocks ?? EmptyPools.Packed<HotkeyExpansionUnlockComponent>(),
            new InventoryStackExpansion(),
            actionCatalog,
            entityActions,
            statusEffectAppliers ?? new StatusEffectApplierRegistry(),
            componentManager.IsRegistered<ImmunityComponent>() ? componentManager.GetMultiPool<ImmunityComponent>() : EmptyPools.Multi<ImmunityComponent>(),
            TestContent.Immunities,
            sources,
            new AuraAnchors(componentManager, new EntityManager(componentManager, initialCapacity: 16), sources, NoAnchorSpawner),
            floatingTextFeed ?? EmptyPools.FloatingTextFeed(),
            effectWorld,
            TeleporterOver(componentManager, effectWorld, eventBus, entityKeys),
            SizeChangesOver(componentManager, effectWorld, entityKeys),
            componentManager.IsRegistered<DisabledActivationComponent>() ? componentManager.GetMultiPool<DisabledActivationComponent>() : EmptyPools.Multi<DisabledActivationComponent>());
    }

    private static SizeChanges SizeChangesOver(ComponentManager componentManager, Game.World.World world, EntityKeys entityKeys)
    {
        var transforms = componentManager.IsRegistered<TransformComponent>() ? componentManager.GetDirectPool<TransformComponent>() : EmptyPools.Direct<TransformComponent>();
        return new SizeChanges(
            new EntityResizer(world, transforms, new SpawnMoves(new Engine.ECS.Systems.FrameEventBuffer<EntityMovedEvent>(), entityKeys)),
            transforms,
            world.NonBlockingComponents,
            componentManager.IsRegistered<SizeChangeComponent>() ? componentManager.GetPackedPool<SizeChangeComponent>() : EmptyPools.Packed<SizeChangeComponent>());
    }

    /// <summary>A teleporter over the pools a test registered; it knows of no skeletons.</summary>
    private static EntityTeleporter TeleporterOver(ComponentManager componentManager, Game.World.World world, EventBus eventBus, EntityKeys entityKeys) => new(
        world,
        componentManager.IsRegistered<TransformComponent>() ? componentManager.GetDirectPool<TransformComponent>() : EmptyPools.Direct<TransformComponent>(),
        new SpawnMoves(new Engine.ECS.Systems.FrameEventBuffer<EntityMovedEvent>(), entityKeys),
        eventBus,
        NoSkeletons,
        componentManager.IsRegistered<MovementComponent>() ? componentManager.GetPackedPool<MovementComponent>() : EmptyPools.Packed<MovementComponent>(),
        componentManager.IsRegistered<PendingWindupComponent>() ? componentManager.GetPackedPool<PendingWindupComponent>() : EmptyPools.Packed<PendingWindupComponent>());

    /// <summary>Holds no skeleton, so nothing in it is ever built or changed.</summary>
    private static readonly CreatureSkeletons NoSkeletons = new(null!, null!, BuiltInTestComponents.RegisterAll(new ComponentManager(1, 1)), new Engine.ECS.Systems.SimulationClock());

    /// <summary>A test built without an entity factory can't place an aura anchor: one that tries fails loudly rather than placing nothing.</summary>
    private static int NoAnchorSpawner(Engine.Math.Vector3Int tile) =>
        throw new InvalidOperationException($"This test has no entity factory to place an aura anchor at {tile} with; build the modules for that.");
}
