using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Effects;
using Game.Modules.Mana.Components;
using Game.Modules.StatModifiers.Components;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.World;
using Game.Blueprints;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.NpcBehavior.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.Inventory;
using Game.Views;

namespace Tests.Fixtures;

/// <summary>Builds an ActionStateView and the EntityActions under it over a test's own pools and catalogs, with no blueprints.</summary>
internal static class TestActionStateViews
{
    public static EntityActions EntityActions(ComponentManager componentManager, ActionCatalog? actionCatalog = null) =>
        Game.Modules.Actions.EntityActions.For(componentManager, actionCatalog ?? new ActionCatalog(), new BlueprintRegistry());

    /// <param name="simulationClock">Null for one that stays on frame 0.</param>
    public static ActionStateView Over(ComponentManager componentManager, ActionCatalog? actionCatalog = null, ItemCatalog? itemCatalog = null, SimulationClock? simulationClock = null)
    {
        var effectServices = EffectServicesOver(componentManager);
        return new(componentManager, EntityActions(componentManager, actionCatalog), itemCatalog ?? new ItemCatalog(), LocalTierRosterOver(componentManager), effectServices,
            TogglesOver(componentManager, effectServices), simulationClock ?? new SimulationClock());
    }

    /// <summary>The creatures of a test's own pools that are in the Local tier; nobody where it registered no tiers.</summary>
    public static LocalTierRoster LocalTierRosterOver(ComponentManager componentManager) =>
        new(componentManager.IsRegistered<NpcDecisionComponent>() ? componentManager.GetPackedPool<NpcDecisionComponent>() : EmptyPools.Packed<NpcDecisionComponent>(),
            componentManager.IsRegistered<ProcessingTierComponent>() ? componentManager.GetDirectPool<ProcessingTierComponent>() : EmptyPools.Direct<ProcessingTierComponent>(),
            new ProcessingTierEvents());

    /// <summary>Toggles over a test's own pool; nothing is on where it registered none.</summary>
    public static Toggles TogglesOver(ComponentManager componentManager, EffectServices effectServices) =>
        new(componentManager.IsRegistered<ActiveToggleComponent>() ? componentManager.GetMultiPool<ActiveToggleComponent>() : EmptyPools.Multi<ActiveToggleComponent>(), effectServices);

    /// <summary>An ActivationPreviews over a test's own pools, as Over's ActionStateView sees them.</summary>
    public static ActivationPreviews Previews(ComponentManager componentManager) =>
        new(EffectServicesOver(componentManager), new Engine.ECS.Systems.SimulationClock());

    /// <summary>The services an ActionStateView asks activation effects through, over a test's own mana and stat modifier pools (empty ones where it registered none).</summary>
    public static EffectServices EffectServicesOver(ComponentManager componentManager) =>
        TestActionEffects.Services(componentManager, new EntityKeys(), new EventBus(), new MathUtility(),
            statModifiers: componentManager.IsRegistered<StatModifierComponent>() ? componentManager.GetMultiPool<StatModifierComponent>() : null,
            mana: componentManager.IsRegistered<ManaComponent>() ? componentManager.GetPackedPool<ManaComponent>() : null);

    /// <summary>A TargetingView over a test's own pools and map, resolving through the same TargetResolution activations do. A pool the test didn't register reads as empty; with no key table nothing can be marked, so every selection lands as Ground.</summary>
    /// <param name="knownWalls">The walls the player knows of; null for all of them.</param>
    public static TargetingView Targeting(ComponentManager componentManager, IMapQuery mapQuery, ActionCatalog? actionCatalog = null, ItemCatalog? itemCatalog = null, EntityKeys? entityKeys = null, Engine.Tiles.ISightBlockers? knownWalls = null) =>
        new(TargetResolution(componentManager, mapQuery, entityKeys), TargetResolution(componentManager, mapQuery, entityKeys, knownWalls));

    /// <summary>The TargetResolution under Targeting.</summary>
    public static TargetResolution TargetResolution(ComponentManager componentManager, IMapQuery mapQuery, EntityKeys? entityKeys = null, Engine.Tiles.ISightBlockers? walls = null) =>
        new(mapQuery, walls ?? mapQuery as Engine.Tiles.ISightBlockers ?? EmptyPools.NoWalls,
                componentManager.IsRegistered<TransformComponent>() ? componentManager.GetDirectPool<TransformComponent>() : EmptyPools.Direct<TransformComponent>(),
                entityKeys ?? new EntityKeys(),
                componentManager.IsRegistered<DeadComponent>() ? componentManager.GetPackedPool<DeadComponent>() : EmptyPools.Packed<DeadComponent>(),
                componentManager.IsRegistered<NonBlockingComponent>() ? componentManager.GetMultiPool<NonBlockingComponent>() : EmptyPools.Multi<NonBlockingComponent>(),
                componentManager.IsRegistered<AbilityScoresComponent>() ? componentManager.GetPackedPool<AbilityScoresComponent>() : EmptyPools.Packed<AbilityScoresComponent>(),
                Engine.ECS.Systems.SimulationScope.Unscoped,
                Game.Modules.Sight.SeesEverything.Instance,
                LayerSensesOver(componentManager));

    /// <summary>Layer senses over a test's own pools; nobody has one where it registered none.</summary>
    public static Game.Modules.Sight.LayerSenses LayerSensesOver(ComponentManager componentManager) =>
        new(componentManager.IsRegistered<Game.Modules.Sight.Components.LayerSenseComponent>() ? componentManager.GetMultiPool<Game.Modules.Sight.Components.LayerSenseComponent>() : EmptyPools.Multi<Game.Modules.Sight.Components.LayerSenseComponent>(),
            componentManager.IsRegistered<TransformComponent>() ? componentManager.GetDirectPool<TransformComponent>() : EmptyPools.Direct<TransformComponent>(),
            Game.Modules.Sight.SeesEverything.Instance);
}
