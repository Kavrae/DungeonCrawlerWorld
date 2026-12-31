using Engine.Settings;
using Game.Modules.Shops;
using Game.Admin;
using Game.Bootstrap;
using Presentation.Input;
using Presentation.MapRendering;
using Presentation.UI;
using Presentation.UI.AbilityScores;
using Presentation.UI.Actions;
using Presentation.UI.Characteristics;
using Presentation.UI.Content;
using Presentation.UI.Details;
using Presentation.UI.FloatingText;
using Presentation.UI.Inventory;
using Presentation.UI.Looting;
using Presentation.UI.Menus;
using Presentation.UI.Options;
using Presentation.UI.Shops;
using Presentation.UI.Targeting;
using Presentation.UI.Trade;
using UIEngine.Bootstrap;
using UIEngine.Input;

namespace DungeonCrawlerWorld;

/// <summary>Registers all UI elements to their own factories with individual element pools.</summary>
public static class ElementFactoryRegistry
{
    public static void RegisterAll(
        UiEngineContext uiEngineContext,
        GameSession gameSession,
        AdminTools adminTools,
        ShellServices shellServices,
        ActionTargetingController actionTargetingController,
        PlayerMovementController playerMovementController,
        PlayerItemDrops playerItemDrops,
        ShopCommands shopCommands,
        MenuCommandCatalog menuCommands,
        ActionHoverDetails actionHoverDetails,
        UserSettingsStore settings,
        UserSettingsStore characterSettings,
        UserSettingsStore uiLayout,
        Game.Characters.CharacterMods mods,
        PlayerSaveLocation saveLocation)
    {
        var elementPool = uiEngineContext.ElementPoolService;
        var mapViewState = shellServices.MapViewState;
        var camera = shellServices.Camera;
        var cursorTextContent = shellServices.CursorTextContent;
        var contextMenuController = shellServices.ContextMenuController;
        var ecsContext = gameSession.EcsContext;
        var componentManager = ecsContext.ComponentManager;
        var world = gameSession.World;
        var catalogs = gameSession.Catalogs;
        var actionCatalog = catalogs.ActionCatalog;
        var itemCatalog = catalogs.ItemCatalog;
        var statusEffectDisplays = catalogs.StatusEffectDisplays;
        var views = gameSession.Views;
        var mapView = views.MapView;
        var commands = gameSession.Commands;
        var gridViews = new GridViewSettings(uiLayout);
        var inventoryServices = new InventoryServices(itemCatalog, views.InventoryView, views.ShopView, views.CurrencyView, views.ActionStateView, views.HotkeyBindingView, shellServices.InputActions, commands.InventoryCommands, shopCommands, commands.CurrencyCommands, catalogs.GameplayTags, shellServices.ItemHoverDetails, playerItemDrops, commands.LootCommands, gridViews, shellServices.AmountPrompt, cursorTextContent);

        uiEngineContext.RegisterFrameworkElementFactories(contextMenuController, cursorTextContent);

        var services = uiEngineContext.ElementServices;
        var sprites = uiEngineContext.SpriteSheetService;
        var floatingTextController = new FloatingTextController(ecsContext.EventBus, gameSession.SimulationClock, mapViewState.Sight, mapViewState.EntityMotion, shellServices.FloatingText);
        var floatingTextRenderer = new FloatingTextRenderer(floatingTextController, shellServices.FloatingText, camera, uiEngineContext.FontService, uiEngineContext.SpriteSheetService);
        var mapRenderer = new MapRenderer(mapView, views.AuraView, mapViewState.Sight, mapViewState.EntityMotion, camera, uiEngineContext.RenderService, uiEngineContext.FontService, uiEngineContext.SpriteSheetService);
        var mapGameOverlay = new MapGameOverlay(mapView, mapViewState, camera, actionTargetingController, playerMovementController, uiEngineContext.FontService);
        var mapDebugOverlay = new MapDebugOverlay(camera, new ProcessingTierDebugShapes(views.ProcessingTierView), uiEngineContext.FontService);
        var mapItemLabels = new MapItemLabels(mapView, mapViewState, camera, views.InventoryView, views.CurrencyView, itemCatalog, uiEngineContext.FontService);
        elementPool.RegisterFactory(() => new MapWindow(
            services,
            mapView,
            mapViewState,
            ecsContext.EventBus,
            camera,
            mapRenderer,
            mapGameOverlay,
            mapDebugOverlay,
            mapItemLabels,
            actionTargetingController,
            playerMovementController,
            contextMenuController,
            floatingTextController,
            floatingTextRenderer,
            new AdminContextMenuOptions(adminTools, shellServices.CursorTextContent.Show),
            shellServices.PointerState,
            shellServices.InputActions));

        elementPool.RegisterFactory(() => new InventoryManagementWindow(
            services, inventoryServices, world, contextMenuController, mapViewState));
        elementPool.RegisterFactory(() => new InventoryItemStackCell(services, sprites));
        elementPool.RegisterFactory(() => new RarityFrameElement(services, sprites));
        elementPool.RegisterFactory(() => new HotbarSlotElement(services));
        elementPool.RegisterFactory(() => new ActionsWindow(services, new ActionsWindowServices(views.ActionStateView, views.HotkeyBindingView, shellServices.InputActions, views.EntityActions, menuCommands, catalogs.GameplayTags, gameSession.SimulationClock, actionTargetingController, mapViewState, contextMenuController, actionHoverDetails, gridViews.Actions)));
        elementPool.RegisterFactory(() => new OptionsMenuWindow(services, menuCommands, views.HotkeyBindingView, shellServices.InputActions, world));
        var sharedInputActions = new InputActionMap(GameInputActions.All, settings);
        elementPool.RegisterFactory(() => new SettingsWindow(services, settings, characterSettings, mods, saveLocation, sharedInputActions, shellServices.InputActions, shellServices.PointerState));
        elementPool.RegisterFactory(() => new ActionDetailsWindow(services, EffectTextNames.Of(catalogs, views.ActionSourceNaming, shellServices.InputActions), views.ActivationPreviews, new ActionDetailsUser(views.ActionStateView, world)));
        elementPool.RegisterFactory(() => new ActionCell(services, sprites));
        elementPool.RegisterFactory(() => new ShopItemStackCell(services, sprites));
        elementPool.RegisterFactory(() => new TradeItemStackCell(services, sprites));
        elementPool.RegisterFactory(() => new EmptyTradeSlotCell(services));

        elementPool.RegisterFactory(() => new AbilityScoreWindow(
            services, views.AbilityScoreView, views.StatModifierView, views.ActionSourceNaming, gameSession.SimulationClock));
        elementPool.RegisterFactory(() => new HealthWindow(
            services, views.HealthView, views.StatModifierView, views.ActionStateView, views.EntityBodyParts, statusEffectDisplays, itemCatalog, catalogs.GameplayTags, gameSession.SimulationClock,
            views.ActionSourceNaming, shellServices.TooltipController));
        elementPool.RegisterFactory(() => new AbilityScoreColumnHeader(services));
        elementPool.RegisterFactory(() => new AbilityScoreModifierRow(services));

        elementPool.RegisterFactory(() => new SecondaryInventoryWindow(
            services, inventoryServices, world, contextMenuController, mapViewState,
            entityNaming: views.EntityNaming, healthView: views.HealthView, actionSourceNaming: views.ActionSourceNaming));
        elementPool.RegisterFactory(() => new ShopWindow(
            services, inventoryServices, world, contextMenuController, mapViewState,
            entityNaming: views.EntityNaming));
        elementPool.RegisterFactory(() => new TradeWindow(
            services, inventoryServices, world, contextMenuController, mapViewState));
        elementPool.RegisterFactory(() => new EntityIconElement(services, sprites, mapView));
        elementPool.RegisterFactory(() => new FootprintIconElement(services));

        elementPool.RegisterFactory(() => new InspectionWindow(services));
        elementPool.RegisterFactory(() => new ItemDetailsWindow(services, EffectTextNames.Of(catalogs, views.ActionSourceNaming, shellServices.InputActions), views.ActionStateView, views.ActivationPreviews, world));
        elementPool.RegisterFactory(() => new ComparisonWindow(services, EffectTextNames.Of(catalogs, views.ActionSourceNaming, shellServices.InputActions)));
        elementPool.RegisterFactory(() => new CurrencyElement(services, sprites));
        elementPool.RegisterFactory(() => new TargetSchematicElement(services));
    }
}
