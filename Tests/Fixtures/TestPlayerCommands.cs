using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Blueprints;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Auras;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Modules.Movement.Pathing;
using Game.Modules.Sight;
using Game.Views;

namespace Tests.Fixtures;

/// <summary>Builds the PlayerCommands a build makes, over a test's own world and pools: every tile explored and seen, and no auras.</summary>
internal static class TestPlayerCommands
{
    /// <param name="walk">The walk the commands drive; null for one of their own (Walk).</param>
    /// <param name="entityActions">Null for one over componentManager and actionCatalog.</param>
    public static PlayerCommands For(
        Game.World.World world,
        ComponentManager componentManager,
        SimulationClock clock,
        EventBus eventBus,
        ActionCatalog? actionCatalog = null,
        ItemCatalog? itemCatalog = null,
        PlayerWalk? walk = null,
        EntityActions? entityActions = null)
    {
        var actions = entityActions ?? TestActionStateViews.EntityActions(componentManager, actionCatalog);
        var targetResolution = TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys);
        var effectServices = TestActionStateViews.EffectServicesOver(componentManager);
        return new PlayerCommands(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetMultiPool<InventoryItemStackComponent>(),
            itemCatalog ?? new ItemCatalog(),
            clock,
            actions,
            targetResolution,
            eventBus,
            walk ?? Walk(world, componentManager),
            new PlayerAttackRules(
                componentManager,
                actions,
                new AttackTargets(componentManager, new BlueprintRegistry(), world.EntityKeys, clock),
                targetResolution,
                effectServices,
                SeesEverything.Instance,
                world.EntityKeys,
                clock),
            TestActionStateViews.TogglesOver(componentManager, effectServices));
    }

    /// <summary>The player's walk over a test's own world, through auraField and auras, or none.</summary>
    public static PlayerWalk Walk(Game.World.World world, ComponentManager componentManager, AuraField? auraField = null, AuraCatalog? auras = null)
    {
        var walkedAuras = auras ?? TestAuras.GlowOnlyCatalog();
        return new PlayerWalk(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            EverythingExplored.Instance,
            SeesEverything.Instance,
            static () => 0,
            new PathFixtureChanges(world),
            auraField ?? new AuraField(world, world, new Game.Terrain.TerrainRegistry(), walkedAuras, new EventBus()),
            walkedAuras,
            world.EntityKeys);
    }

    private sealed class EverythingExplored : Game.World.IExploredTiles
    {
        public static readonly EverythingExplored Instance = new();

        public bool IsExplored(Vector3Int tile) => true;
    }
}
