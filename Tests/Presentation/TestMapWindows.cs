using UIEngine.TileMaps;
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
using Game.Modules.Movement.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI;
using Presentation.UI.FloatingText;
using Presentation.UI.Inventory;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>A real MapWindow over a bare world, with everything it needs built headlessly, in an element pool of its own.</summary>
internal static class TestMapWindows
{
    public const int PlayerEntityId = 1;

    public sealed record MapWindowHarness(
        Game.World.World World,
        MapViewState MapViewState,
        MapWindow MapWindow,
        ComponentManager ComponentManager,
        ActionTargetingController ActionTargetingController,
        MapViewQuery MapView,
        MapGameOverlay Overlay,
        PlayerMovementController PlayerMovement,
        TileMapCamera Camera,
        PointerState PointerState,
        TestEntitySteps Steps);

    private sealed class EverythingExplored : Game.World.IExploredTiles
    {
        public static readonly EverythingExplored Instance = new();

        public bool IsExplored(Vector3Int tile) => true;
    }

    /// <summary>The world's walls, less those on tiles still in unexploredTiles.</summary>
    private sealed class WallsKnownExcept(Game.World.World world, HashSet<Vector3Int> unexploredTiles) : Engine.Tiles.ISightBlockers
    {
        public int Version => HashCode.Combine(world.SightVersion, unexploredTiles.Count);

        public bool BlocksSight(int x, int y, int z) => world.BlocksSight(x, y, z) && !unexploredTiles.Contains(new Vector3Int(x, y, z));
    }

    /// <param name="playerPosition">Where a PlayerControlled player (PlayerEntityId) stands, with every hotkey slot unlocked; null for no player.</param>
    /// <param name="sight">What the player can see; null for everything.</param>
    /// <param name="playerSize">The player's footprint; null for one tile.</param>
    /// <param name="unexploredTiles">Tiles whose walls the player hasn't seen, read live; null for none.</param>
    public static MapWindowHarness Create(int mapSizeX, int mapSizeY, int mapSizeZ, Vector3Int? playerPosition, ActionCatalog? actionCatalog = null, ItemCatalog? itemCatalog = null, IItemDropPlacement? dropPlacement = null, IMapSight? sight = null, Vector2Byte? playerSize = null, ITileProjection? projection = null, HashSet<Vector3Int>? unexploredTiles = null)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(mapSizeX, mapSizeY, mapSizeZ)));
        var steps = new TestEntitySteps();
        var simulationClock = new SimulationClock();
        var pointerState = new PointerState();
        var mapViewState = new MapViewState { Sight = sight ?? FullMapSight.Instance, EntityMotion = new MapEntityMotion(steps) };
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(100, 50));

        if (playerPosition is { } position)
        {
            var playerTransform = new TransformComponent(position, playerSize ?? new Vector2Byte(1, 1));
            TestTransforms.Set(componentManager, PlayerEntityId, playerTransform);
            world.PlaceEntityOnMap(PlayerEntityId, position, ref playerTransform);
            componentManager.Merge(PlayerEntityId, new MovementComponent(null, null));
            // Fully unlocked -- these tests are about arm/target/confirm behavior, not the Expansion lock itself, so default to every slot being usable rather than incidentally locking out whichever slot a given test happens to bind to.
            componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 20));
            world.EntityKeys.Issue(PlayerEntityId);
            world.PlayerEntityId = PlayerEntityId;
        }

        var resolvedActionCatalog = actionCatalog ?? new ActionCatalog();
        var resolvedItemCatalog = itemCatalog ?? new ItemCatalog();
        var terrain = new Game.Terrain.TerrainRegistry();
        var mapView = new MapViewQuery(world, componentManager, terrain, creatures: new BlueprintRegistry(), new Game.Modules.Inventory.ItemCatalog(), new SimulationClock(), Game.Modules.Sight.SeesEverything.Instance);
        var camera = new TileMapCamera(new MapViewTileArea(mapView), projection ?? ThreeQuarterTestView.Projection, ThreeQuarterTestView.TileScale);
        var eventBus = new EventBus();
        var auras = TestAuras.GlowOnlyCatalog();
        var auraField = new AuraField(world, world, terrain, auras, eventBus);
        var playerWalk = new PlayerWalk(world, componentManager.GetDirectPool<TransformComponent>(), componentManager.GetPackedPool<MovementComponent>(), EverythingExplored.Instance, Game.Modules.Sight.SeesEverything.Instance, static () => 0, new Game.Modules.Movement.Pathing.PathFixtureChanges(world), auraField, auras, world.EntityKeys);
        var playerCommands = new PlayerCommands(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetMultiPool<InventoryItemStackComponent>(),
            resolvedItemCatalog,
            new SimulationClock(),
            TestActionStateViews.EntityActions(componentManager, resolvedActionCatalog),
            TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys),
            eventBus,
            playerWalk,
            new PlayerAttackRules(
                componentManager,
                TestActionStateViews.EntityActions(componentManager, resolvedActionCatalog),
                new AttackTargets(componentManager, new BlueprintRegistry(), world.EntityKeys, new SimulationClock()),
                TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys),
                TestActionStateViews.EffectServicesOver(componentManager),
                Game.Modules.Sight.SeesEverything.Instance,
                world.EntityKeys,
                new SimulationClock()));
        var actionTargeting = new ActionTargetingController(
            world,
            mapViewState,
            camera,
            new UiLayerStack(),
            resolvedItemCatalog,
            new TransformView(componentManager),
            new HotkeyBindingView(componentManager),
            new InventoryView(componentManager, resolvedItemCatalog, world),
            TestActionStateViews.Over(componentManager, resolvedActionCatalog, resolvedItemCatalog),
            TestActionStateViews.Targeting(componentManager, world, resolvedActionCatalog, resolvedItemCatalog, world.EntityKeys, new WallsKnownExcept(world, unexploredTiles ?? [])),
            playerCommands, simulationClock: new SimulationClock(), dropPlacement: dropPlacement ?? new TestPlayerItemDrops(), menuCommands: new MenuCommandCatalog());
        var playerMovement = new PlayerMovementController(playerCommands, playerWalk, camera);

        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());

        var auraView = TestAuraViews.Over(auraField, auras);

        var floatingTextController = new FloatingTextController(eventBus, simulationClock, mapViewState.Sight, mapViewState.EntityMotion);
        var floatingTextRenderer = new FloatingTextRenderer(floatingTextController, camera, fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver));

        var services = TestElementServices.For(windowService, fontService);
        var mapRenderer = new MapRenderer(mapView, auraView, mapViewState.Sight, mapViewState.EntityMotion, camera, services.RenderService, fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver));
        var mapGameOverlay = new MapGameOverlay(mapView, mapViewState, camera, actionTargeting, playerMovement, fontService);

        var mapItemLabels = new MapItemLabels(mapView, mapViewState, camera, new InventoryView(componentManager, resolvedItemCatalog, world), new CurrencyView(componentManager), resolvedItemCatalog, fontService);

        windowService.RegisterFactory(() => new MapWindow(
            services, mapView, mapViewState, eventBus,
            camera, mapRenderer, mapGameOverlay, mapItemLabels, actionTargeting, playerMovement, contextMenuController, floatingTextController, floatingTextRenderer, new AdminContextMenuOptions(TestAdminTools.Create(), static _ => { }), pointerState));

        var mapWindow = windowService.CreateElement<MapWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(1256, 776), DisplayMode = ElementDisplayMode.Fixed },
        });
        mapWindow.Initialize();

        return new MapWindowHarness(world, mapViewState, mapWindow, componentManager, actionTargeting, mapView, mapGameOverlay, playerMovement, camera, pointerState, steps);
    }
}
