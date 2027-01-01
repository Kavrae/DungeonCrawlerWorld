using Engine.Diagnostics;
using Engine.ECS.Context;
using Engine.Events;
using Engine.Settings;
using Game.Bootstrap;
using Game.Modules.Movement.Components;
using Game.Notifications;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.MapRendering;
using Presentation.Settings;
using Presentation.UI;
using Presentation.UI.AbilityScores;
using Presentation.UI.Actions;
using Presentation.UI.Chrome;
using Presentation.UI.Content;
using Presentation.UI.Details;
using Presentation.UI.Diagnostics;
using Presentation.UI.FloatingText;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;
using Presentation.UI.Menus;
using Presentation.UI.Notifications;
using Presentation.UI.Options;
using UIEngine.Bootstrap;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace DungeonCrawlerWorld;

/// <summary>Builds the app's specific screen on top of the services UiEngineBootstrapper already constructed.</summary>
/// <cleanupVersion>1</cleanupVersion>>
public static class ShellBootstrapper
{
    /// <summary>Builds the game shell context.</summary>
    /// <param name="uiEngine"></param>
    /// <param name="worldSession">The game session the shell shows, and the app-owned pieces around it.</param>
    /// <param name="screenSize"></param>
    /// <param name="mapTileScale">Pixels a map tile is drawn at (GameMapView.DefaultTileScale unless the game was asked for another).</param>
    /// <param name="exitGame">Closes the game: the options menu's Exit Game.</param>
    /// <param name="playerStartup">The player's settings, opened with PlayerSettings.Application, PlayerSettings.Character and UiLayoutSettings.All, where their files are, and what to tell them about that.</param>
    /// <param name="opensStartupNotices">Whether playerStartup's notices open at once, which pauses the game until they are read; otherwise they wait among the unread ones.</param>
    /// <param name="diagnostics">What the Diagnostics window (F3) reads its rates, gauges and leak findings from; null shows only what the window reads from the session itself.</param>
    /// <returns></returns>
    public static ShellContext Build(UiEngineContext uiEngine, WorldSessionContext worldSession, Vector2 screenSize, int mapTileScale, Action exitGame, PlayerStartup playerStartup, bool opensStartupNotices, DiagnosticsEngine? diagnostics = null)
    {
        var settings = playerStartup.Settings;
        HudChrome.ResolveLayout(screenSize);
        var placedWindows = new PlacedWindows(playerStartup.UiLayout, screenSize);

        var gameSession = worldSession.GameSession;
        var world = gameSession.World;
        var ecsContext = gameSession.EcsContext;
        var catalogs = gameSession.Catalogs;
        var views = gameSession.Views;
        var commands = gameSession.Commands;

        var pointerState = new PointerState();
        var cursorTextContent = new CursorTextContent(pointerState, uiEngine.FontService);
        var uiLayers = new UiLayerStack();
        var shellServices = new ShellServices(
            uiLayers,
            new MapViewState { ReservedEntityIds = worldSession.ReservedEntityIds, Sight = new PlayerMapSight(views.SightView, views.LayerSenseView), EntityMotion = new MapEntityMotion(views.EntityStepView) },
            GameMapView.CameraOver(views.MapView, mapTileScale),
            new ContextMenuController(new DropdownController(uiEngine.ElementPoolService, uiEngine.RenderService)),
            new TooltipController(),
            pointerState,
            cursorTextContent,
            new ItemHoverDetails(cursorTextContent),
            new ItemDetailsModeSetting(),
            new FloatingTextDisplay(),
            new AmountPrompt(uiEngine.ElementPoolService, uiLayers, screenSize),
            new InputActionMap(GameInputActions.All, playerStartup.CharacterSettings, Console.Error.WriteLine));
        var mapViewState = shellServices.MapViewState;
        var contextMenuController = shellServices.ContextMenuController;
        var tooltipController = shellServices.TooltipController;

        var itemDropPlacement = new ItemDropPlacement(commands.ItemDropCommands, mapViewState);
        var menuCommands = new MenuCommandCatalog();
        var actionTargetingController = new ActionTargetingController(
            world,
            mapViewState,
            shellServices.Camera,
            uiLayers,
            catalogs.ItemCatalog,
            views.TransformView,
            views.HotkeyBindingView,
            views.InventoryView,
            views.ActionStateView,
            views.TargetingView,
            commands.PlayerCommands,
            gameSession.SimulationClock,
            itemDropPlacement,
            menuCommands);
        _ = new PlayerSettingsApplier(playerStartup.CharacterSettings, mapViewState, actionTargetingController, shellServices.DetailsMode, shellServices.FloatingText);
        var playerMovementController = new PlayerMovementController(commands.PlayerCommands, views.PlayerWalk, shellServices.Camera);
        var playerItemDrops = new PlayerItemDrops(actionTargetingController);
        var dropCursorText = new DropCursorText(shellServices.CursorTextContent, actionTargetingController);
        _ = new ArmedDropHover(views.MapView, mapViewState, dropCursorText, actionTargetingController);
        _ = new ActivationRefusalCursorText(shellServices.CursorTextContent, actionTargetingController);
        _ = new WalkRefusalCursorText(shellServices.CursorTextContent, playerMovementController);
        var actionWindows = new ElementGroup();
        ActionsWindowController? actionsController = null;
        var detailsContents = new DetailsContentFactory(uiEngine.ElementServices, EffectTextNames.Of(catalogs, views.ActionSourceNaming, shellServices.InputActions), views.ActionStateView, views.ActivationPreviews, world);
        var comparisonWindow = new ComparisonWindowController(uiEngine.ElementPoolService, () => screenSize, shellServices.DetailsMode);
        var actionDetails = new ActionDetailsCoordinator(uiEngine.ElementPoolService, screenSize, pointerState, shellServices.CursorTextContent, actionWindows, shellServices.DetailsMode, mapViewState, views.ActionStateView, views.HotkeyBindingView, shellServices.InputActions, menuCommands, world, comparisonWindow, detailsContents, () => actionsController?.Window);
        var dragGhostContent = new DragGhostContent(pointerState, actionTargetingController, world, views.ActionStateView, catalogs.ItemCatalog, views.InventoryView, views.CurrencyView, uiEngine.FontService, uiEngine.SpriteSheetService, menuCommands, dropCursorText);

        var shopCommands = commands.ShopCommands.WithTradeOffers(worldSession.ReservedEntityIds.TradeOfferPlayerEntityId, worldSession.ReservedEntityIds.TradeOfferShopEntityId);
        ElementFactoryRegistry.RegisterAll(uiEngine, gameSession, worldSession.AdminTools, shellServices, actionTargetingController, playerMovementController, playerItemDrops, shopCommands, menuCommands, actionDetails.HoverDetails, settings, playerStartup.CharacterSettings, playerStartup.UiLayout, playerStartup.Mods, playerStartup.CreateSaveLocation());

        contextMenuController.Dropdowns.Initialize(uiLayers);
        tooltipController.Initialize(uiEngine.ElementPoolService, uiLayers);
        actionDetails.Initialize(uiLayers);
        comparisonWindow.Initialize(uiLayers);

        var mapWindow = BuildBaseWindows(uiEngine, uiLayers);
        var (questTriggerWindow, hotbarContent, inspectionWindow) = BuildStaticHudWindows(uiEngine, gameSession, screenSize, mapViewState, uiLayers, tooltipController, contextMenuController, pointerState, worldSession.AdminTools.ComponentPropertyEdits, menuCommands, shellServices.InputActions);
        mapWindow.OnInspectionOpened = () => inspectionWindow.SetDisplayMode(ElementDisplayMode.Fixed);
        var (notificationCenter, healthController) = BuildDynamicHudWindows(uiEngine, world, ecsContext.EventBus, contextMenuController, uiLayers, placedWindows);
        var itemWindows = new ItemWindowCoordinator(uiEngine.ElementPoolService, shellServices, world, mapWindow, actionTargetingController, views.InventoryView, catalogs.ItemCatalog, catalogs.LootboxCatalog, commands.LootCommands, commands.LootboxCommands, worldSession.ReservedEntityIds, comparisonWindow, detailsContents, placedWindows);
        var hotbarController = BuildHotbarController(mapViewState, hotbarContent, actionTargetingController, tooltipController, contextMenuController, playerItemDrops, shellServices.AmountPrompt);
        BuildUserWindows(uiEngine, [dragGhostContent, shellServices.CursorTextContent], uiLayers);

        var abilityScoreController = BuildAbilityScoreWindowController(uiEngine, world, views.InventoryView, itemWindows.Inventory, mapWindow, contextMenuController, uiLayers, tooltipController, placedWindows);
        actionsController = new ActionsWindowController(uiEngine.ElementPoolService, world, mapWindow, itemWindows.Inventory, contextMenuController, actionWindows, mapViewState, placedWindows);
        itemWindows.ItemComparison.OnComparisonStarting = () =>
        {
            actionDetails.Comparison.ClearComparison();
            actionDetails.ActionDetails.Close();
        };
        actionDetails.Comparison.OnComparisonStarting = () =>
        {
            itemWindows.ItemComparison.ClearComparison();
            itemWindows.ItemDetails.Close();
        };
        actionsController.Initialize(uiLayers);
        var diagnosticsController = BuildDiagnosticsWindowController(uiEngine, ecsContext, diagnostics, contextMenuController, uiLayers, placedWindows);

        // A destroyed entity's id is reused straight away, so nothing on screen may keep pointing at
        // it: whatever it was selected in, or open for, lets go before the id means someone else.
        ecsContext.EntityManager.EntityDestroying += entityId =>
        {
            if (mapViewState.InspectedEntityId == entityId)
            {
                mapViewState.InspectedEntityId = -1;
            }

            itemWindows.ReleaseEntity(entityId);
        };

        var targetingModeSwitch = new TargetingModeSwitch(mapViewState, views.ActionStateView, world, shellServices.CursorTextContent);
        BuiltInMenuCommands.Register(menuCommands, healthController, actionsController, itemWindows.Inventory, abilityScoreController, targetingModeSwitch);
        var optionsMenu = new OptionsMenuController(uiEngine.ElementPoolService, uiLayers, screenSize, menuCommands, placedWindows, exitGame);
        var mapClickCursorText = new MapClickCursorText(shellServices.CursorTextContent, mapWindow, uiLayers);
        IUiInputHandler[] inputHandlers =
        [
            new AdminModeInputHandler(),
            new HotbarKeyInputHandler(actionTargetingController),
            new InputActionHandler(GameInputActions.ToggleDiagnostics, diagnosticsController.ToggleDiagnosticsWindow),
            new InputActionHandler(GameInputActions.SwitchTargetingMode, targetingModeSwitch.Switch),
            new SelectAllItemsInputHandler(pointerState, uiLayers, mapViewState.ItemSelection),
            new ComparisonInputHandler(itemWindows.ItemComparison),
            new ComparisonInputHandler(actionDetails.Comparison),
            new OptionsMenuInputHandler(optionsMenu),
            new HotbarInputHandler(hotbarController),
            new ActivationRefusalInputHandler(),
            new MapClickRefusalInputHandler(mapClickCursorText),
        ];
        var stackMoves = new StackMoves(catalogs.ItemCatalog, views.InventoryView, views.ShopView, commands.InventoryCommands, shopCommands);
        var currencyMoves = new CurrencyMoves(views.CurrencyView, commands.CurrencyCommands, shopCommands);
        actionTargetingController.ShopDrops = new ShopDrops(views.MapView, mapViewState, views.ActionStateView, stackMoves, currencyMoves, mapWindow, playerMovementController);
        var inventoryTransferDropHandler = new InventoryTransferDropHandler(mapViewState, views.ShopView, views.CurrencyView, views.InventoryView, stackMoves, currencyMoves, world, shellServices.AmountPrompt);
        var itemPickupRule = new ItemPickupRule(mapViewState, catalogs.ItemCatalog, views.InventoryView, views.ShopView, world);
        IContentDropHandler[] movingDropHandlers =
        [
            itemPickupRule,
            new PickupRefusalCursorText(itemPickupRule, shellServices.CursorTextContent),
            new ItemDragDetailsDismissal(itemWindows, shellServices.ItemHoverDetails),
            new ActionDragDetailsDismissal(actionDetails),
            new HotbarBindingDropHandler(hotbarContent, world, views.ShopView, mapViewState, stackMoves, shellServices.AmountPrompt),
            new ActionCellDropRefusal(),
            inventoryTransferDropHandler,
            new MapDropHandler(views.MapView, views.ShopView, mapViewState, inventoryTransferDropHandler, playerItemDrops, stackMoves, currencyMoves, shellServices.AmountPrompt),
        ];
        IContentDropHandler[] contentDropHandlers =
        [
            .. movingDropHandlers,
            new DragDropArming(views.MapView, mapViewState, playerItemDrops, actionTargetingController, dropCursorText, views.InventoryView, [.. movingDropHandlers.OfType<IDropRefusalReason>()]),
        ];
        var inputController = new UiInputController(uiLayers, screenSize, pointerState, inputHandlers, contentDropHandlers, contextMenuController.Dropdowns, tooltipController, shellServices.InputActions);
        inputController.SetDefaultFocusElement(mapWindow);
        inputController.FocusElement(mapWindow);
        optionsMenu.FocusElement = inputController.FocusElement;

        // A notification popping up (fresh, or promoted from the unread queue) takes focus --
        // see NotificationCenter.ActiveNotificationOpened.
        notificationCenter.ActiveNotificationOpened += notificationWindow => inputController.FocusElement(notificationWindow);
        shellServices.AmountPrompt.Opened += numberBox => inputController.FocusElement(numberBox);
        shellServices.AmountPrompt.Opened += _ => actionDetails.HoverDetails.IsAmountAsked = true;
        shellServices.AmountPrompt.Closed += () => actionDetails.HoverDetails.IsAmountAsked = false;

        // Opening the quest composer focuses its TextBox (via UiInputController.SetFocus's
        // own NextTextBoxAfter redirect) immediately -- OpenQuestComposer returns the popup
        // synchronously, so this can call FocusWindow directly instead of needing an event.
        // The composer popup overlaps the fullscreen map like any other popup, and (unlike the
        // always-visible StaticHUD panels) isn't guaranteed to stay above a map click while it's
        // open -- DynamicHUD tier, the same tier NotificationCenter's own popups already use,
        // not Base/StaticHUD.
        questTriggerWindow.Clicked += _ => inputController.FocusElement(OpenQuestComposer(uiEngine.ElementPoolService, notificationCenter, uiLayers));

        foreach (var notice in worldSession.LoadedSaveNotice is { } loadedSaveNotice ? playerStartup.Notices.Append(loadedSaveNotice) : playerStartup.Notices)
        {
            notificationCenter.AddNotification(NotificationCategory.System, notice.Text, showImmediately: opensStartupNotices, title: notice.Title);
        }

        return new ShellContext(mapWindow, notificationCenter, uiLayers, inputController, new UiLayerHost(uiLayers, uiEngine.RenderService), mapClickCursorText);
    }

    /// <summary>Base tier: the map itself plus the debug stats footer directly beneath it -- see UiInputController's own doc comment for what each of the four tiers means. MapWindow's own factory (and every other pooled type's) is already registered by the time this runs -- see Build's ElementFactoryRegistry.RegisterAll call.</summary>
    private static MapWindow BuildBaseWindows(
        UiEngineContext uiEngine, UiLayerStack layers)
    {
        var mapWindow = uiEngine.ElementPoolService.CreateElement<MapWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.MapWindowPosition,
                Size = HudChrome.MapWindowSize,
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions
            {
                ShowBorder = true,
                ShowTitle = false,
                CanUserScrollHorizontal = true,
                CanUserScrollVertical = true,
                ScrollbarVisibility = ScrollbarVisibility.Hidden,
            },
        });
        mapWindow.Initialize();
        layers.Add(UiLayer.Base, mapWindow);

        return mapWindow;
    }

    /// <summary>StaticHUD tier: the player health bar, action lock, status effects, InspectionWindow, the hotbar and its menu sidebar, and the quest trigger -- see UiInputController's own doc comment for what each of the four tiers means. questTriggerWindow is returned for Build, which wires its Clicked event once the DynamicHUD tier (needed by OpenQuestComposer) also exists. hotbarContent and inspectionWindow are returned too, for BuildHotbarController and Build's own OnInspectionOpened wiring respectively.</summary>
    private static (TextWindow QuestTriggerWindow, HotbarContent HotbarContent, InspectionWindow InspectionWindow) BuildStaticHudWindows(
        UiEngineContext uiEngine, GameSession gameSession, Vector2 screenSize, MapViewState mapViewState, UiLayerStack layers, TooltipController tooltipController, ContextMenuController contextMenuController, PointerState pointerState, Engine.ECS.Properties.ComponentPropertyEdits componentPropertyEdits, MenuCommandCatalog menuCommands, InputActionMap inputActions)
    {
        var world = gameSession.World;
        var ecsContext = gameSession.EcsContext;
        var catalogs = gameSession.Catalogs;
        var mapView = gameSession.Views.MapView;
        var simulationClock = gameSession.SimulationClock;

        var playerHealthBarWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.PlayerHealthBarPosition,
                Size = PlayerResourceBarContent.Size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            // BorderSize left at the default (1,1) -- a thinner outset reads as a subtle bevel rather than a heavy frame.
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true, BorderStyle = BorderStyle.Outset, CanUserFocus = false },
        });
        playerHealthBarWindow.SetContent(PlayerResourceBarContent.ForHealth(world, gameSession.Views.HealthView, gameSession.Views.EntityBodyParts, gameSession.Views.StatModifierView, uiEngine.FontService, layers));
        playerHealthBarWindow.Initialize();
        layers.Add(UiLayer.StaticHud, playerHealthBarWindow);

        var playerManaBarWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.PlayerManaBarPosition,
                Size = PlayerResourceBarContent.Size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true, BorderStyle = BorderStyle.Outset, CanUserFocus = false },
        });
        playerManaBarWindow.SetContent(PlayerResourceBarContent.ForMana(world, gameSession.Views.ActionStateView, uiEngine.FontService, layers));
        playerManaBarWindow.Initialize();
        layers.Add(UiLayer.StaticHud, playerManaBarWindow);

        var actionLockWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.ActionLockPosition,
                Size = ActionLockContent.Size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true, BorderStyle = BorderStyle.Outset, CanUserFocus = false },
        });
        actionLockWindow.SetContent(new ActionLockContent(world, gameSession.Views.ActionStateView, mapView, uiEngine.FontService, simulationClock));
        actionLockWindow.Initialize();
        layers.Add(UiLayer.StaticHud, actionLockWindow);

        var playerStatusEffectsWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.PlayerStatusEffectsPosition,
                Size = PlayerStatusEffectsContent.Size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = false, CanUserFocus = false },
        });
        playerStatusEffectsWindow.SetContent(new PlayerStatusEffectsContent(world, gameSession.Views.HealthView, gameSession.Views.StatModifierView, gameSession.Views.ActionStateView, catalogs.ItemCatalog, catalogs.GameplayTags, uiEngine.FontService, uiEngine.SpriteSheetService, catalogs.StatusEffectDisplays, simulationClock, gameSession.Views.ActionSourceNaming, tooltipController, pointerState));
        playerStatusEffectsWindow.Initialize();
        layers.Add(UiLayer.StaticHud, playerStatusEffectsWindow);

        // Right-aligned column, directly beneath the status effects row -- see HudChrome.
        // ResolveLayout's own MinimapReserve constant for why headroom is left above the
        // hotbar's worst-case (fully expanded) top edge. Right edge aligned with the health bar,
        // wide enough for its field rows (HudChrome.InspectionWindowWidth).
        var inspectionWindow = uiEngine.ElementPoolService.CreateElement<InspectionWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HudChrome.InspectionWindowPosition,
                Size = HudChrome.InspectionWindowSize,
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                ShowTitleWhenMinimized = true,
                CanUserClose = false,
                CanUserMinimize = true,
            },
        });
        inspectionWindow.SetContent(new InspectionWindowContent(world, mapView, mapViewState, ecsContext.ComponentManager, ecsContext.EntityManager, uiEngine.ElementPoolService, catalogs.Definitions, catalogs.ItemCatalog, gameSession.Internals.SpawnRecordRebuilder, gameSession.Internals.Skeletons, gameSession.Views.AuraView, gameSession.Views.SightView, gameSession.Views.ActionSourceNaming, gameSession.Views.NpcDecisions, gameSession.Views.ComponentInspection, componentPropertyEdits));
        inspectionWindow.Initialize();
        layers.Add(UiLayer.StaticHud, inspectionWindow);

        // Bottom-center, overlaying the map -- StaticHUD tier draws over Base, the same way
        // selectionWindow/playerHealthBarWindow already do. HotbarContent's Size depends on the
        // player's currently-unlocked Expansion slot count, so it's constructed first and its own
        // Size read to size/position this window -- see HotbarContent.RefreshLayoutIfChanged for
        // how it keeps itself bottom-anchored/horizontally-centered as that Size changes later.
        var hotbarContent = new HotbarContent(world, mapViewState, gameSession.Views.HotkeyBindingView, gameSession.Views.InventoryView, gameSession.Views.ActionStateView, gameSession.Commands.HotkeyBindingCommands, catalogs.ItemCatalog, uiEngine.FontService, uiEngine.SpriteSheetService, screenSize, simulationClock, menuCommands, inputActions, gameSession.Views.EntityActions, EffectTextNames.Of(catalogs), contextMenuController);
        var hotbarSize = hotbarContent.Size;
        var hotbarWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = HotbarContent.ComputeBottomCenteredPosition(hotbarSize, screenSize),
                Size = hotbarSize,
                MaximumSize = HotbarContent.MaximumSize,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = false, CanUserFocus = false },
        });
        hotbarWindow.SetContent(hotbarContent);
        hotbarWindow.Initialize();
        layers.Add(UiLayer.StaticHud, hotbarWindow);
        layers.MarkMenuModeExempt(hotbarWindow);

        var menuSidebarWindow = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = MenuSidebarChrome.Position, Size = HotbarContent.MenuSidebarSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = false, CanUserFocus = false },
        });
        menuSidebarWindow.Initialize();
        hotbarContent.AddMenuSidebar(menuSidebarWindow);
        layers.Add(UiLayer.StaticHud, menuSidebarWindow);
        layers.MarkMenuModeExempt(menuSidebarWindow);

        // TEMPORARY First concrete TextBox consumer (see the Text input TODO) -- a multiline TextBox in
        // a closeable popup that submits into a new Quest notification. "New Quest" is a
        // clickable TextWindow the same way NotificationCenter's own summary-bar entries are
        // (see NotificationCenter.Initialize's countWindow.Clicked wiring). StaticHUD tier --
        // overlays the fullscreen map, same reasoning as selectionWindow above.
        var questTriggerWindow = uiEngine.ElementPoolService.CreateElement<TextWindow>(null, new ElementOptions
        {
            // Left margin matches the notification count window's (HudChrome.Margin.X).
            Layout = new ElementLayoutOptions { RelativePosition = HudChrome.QuestTriggerWindowPosition, Size = HudChrome.QuestTriggerWindowSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.LightGray },
            Text = new TextOptions { Text = "New Quest" },
        });
        questTriggerWindow.Initialize();
        layers.Add(UiLayer.StaticHud, questTriggerWindow);

        return (questTriggerWindow, hotbarContent, inspectionWindow);
    }

    /// <summary>DynamicHUD tier: NotificationCenter owns/populates its own folder+popups, and HealthWindowController its window (both add to UiLayer.DynamicHud specifically) -- see UiLayer's own doc comment for what each tier means. Build also passes the same layer stack into OpenQuestComposer later, since that popup belongs in DynamicHud too.</summary>
    private static (NotificationCenter NotificationCenter, HealthWindowController Health) BuildDynamicHudWindows(UiEngineContext uiEngine, World world, EventBus eventBus, ContextMenuController contextMenuController, UiLayerStack layers, PlacedWindows placedWindows)
    {
        var notificationCenter = new NotificationCenter(uiEngine.ElementPoolService, eventBus, layers, contextMenuController);
        notificationCenter.Initialize();

        var health = new HealthWindowController(uiEngine.ElementPoolService, world, contextMenuController, placedWindows);
        health.Initialize(layers);

        return (notificationCenter, health);
    }

    /// <summary>Built after InventoryWindowController (whose PlayerInventoryWindow accessor this abilityScoreController reads to cascade its own window beside a live Inventory window -- see AbilityScoreWindowController.CreateAbilityScoreWindow) and MapWindow.</summary>
    private static AbilityScoreWindowController BuildAbilityScoreWindowController(
        UiEngineContext uiEngine, World world, InventoryView inventoryView, InventoryWindowController inventory, MapWindow mapWindow, ContextMenuController contextMenuController, UiLayerStack layers, TooltipController tooltipController, PlacedWindows placedWindows)
    {
        var abilityScoreController = new AbilityScoreWindowController(uiEngine.ElementPoolService, world, inventoryView, inventory, mapWindow, contextMenuController, tooltipController, placedWindows);
        abilityScoreController.Initialize(layers);
        return abilityScoreController;
    }

    /// <summary>Registers the Diagnostics window's factory here rather than in ElementFactoryRegistry, since only this method has the DiagnosticsEngine it reads.</summary>
    private static DiagnosticsWindowController BuildDiagnosticsWindowController(
        UiEngineContext uiEngine, EcsContext ecsContext, DiagnosticsEngine? diagnostics, ContextMenuController contextMenuController, UiLayerStack layers, PlacedWindows placedWindows)
    {
        var elementPool = uiEngine.ElementPoolService;
        elementPool.RegisterFactory(() => new DiagnosticsWindow(
            uiEngine.ElementServices, ecsContext.EntityManager, ecsContext.ComponentManager.GetPackedPool<MovementComponent>(), ecsContext.SystemManager.Clock, diagnostics));
        return new DiagnosticsWindowController(elementPool, layers, contextMenuController, placedWindows);
    }

    /// <summary>Constructs HotbarController -- its Armed Hotkey Summary popup is shown/hidden through the shared TooltipController (built once at the top of Build), not a window of its own. Needs mapViewState/hotbarContent (from BuildStaticHudWindows) and actionTargetingController (constructed at the top of Build, shared with MapWindow's own factory).</summary>
    private static HotbarController BuildHotbarController(
        MapViewState mapViewState, HotbarContent hotbarContent, ActionTargetingController actionTargeting, TooltipController tooltipController, ContextMenuController contextMenuController, PlayerItemDrops playerItemDrops, AmountPrompt amountPrompt) =>
        new(mapViewState, hotbarContent, actionTargeting, tooltipController, contextMenuController, playerItemDrops, amountPrompt);

    /// <summary>User tier: one zero-size, transparent window per content drawn at the pointer through PointerState (the drag ghost, cursor text, the hovered item's name) -- see UiLayer's own doc comment for what this tier is for.</summary>
    /// <remarks>Each content draws at the live mouse position, not relative to its window's bounds, so a window exists only to host its content and get its DrawContent called.</remarks>
    private static void BuildUserWindows(UiEngineContext uiEngine, IElementContent[] cursorContents, UiLayerStack layers)
    {
        foreach (var cursorContent in cursorContents)
        {
            var window = uiEngine.ElementPoolService.CreateElement<Window>(null, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = Vector2.Zero, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            });
            window.SetContent(cursorContent);
            window.Initialize();
            layers.Add(UiLayer.User, window);
        }
    }

    /// <summary>TEMPORARYOpens a fresh closeable popup with one multiline TextBox; submitting posts a Quest notification and closes the popup. Returns the popup so the caller can focus it.</summary>
    private static Window OpenQuestComposer(ElementPoolService windowService, NotificationCenter notificationCenter, UiLayerStack layers)
    {
        var textBoxMaximumSize = new Vector2(400, 190);

        // WrapContent: the popup fits around the TextBox and follows it as it grows.
        var popup = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(200, 250), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = "New Quest (Enter to submit)", CanUserClose = true, CanUserMove = true },
        });
        popup.Initialize();
        layers.Add(UiLayer.DynamicHud, popup);

        // Pooled and reused for the next "New Quest" click (see WindowService) -- must detach
        // itself and remove the closed instance from uiLayers, the same cleanup
        // NotificationCenter.OnActiveNotificationClosed already does for its own popups, or a
        // reopened composer would eventually add the same recycled instance to
        // UiLayer.DynamicHud twice.
        void onClosed(Element closedWindow)
        {
            closedWindow.Closed -= onClosed;
            layers.Remove(UiLayer.DynamicHud, closedWindow);
        }

        popup.Closed += onClosed;

        // Size.Y is only a starting point -- TextBox.AutoSizeToContent immediately shrinks it
        // to a 2-line minimum on Initialize, then grows it back up as text is typed, capped at
        // MaximumSize.Y; CanUserScrollVertical covers anything typed beyond that cap.
        var textBox = windowService.CreateElement<TextBox>(popup, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = textBoxMaximumSize, MaximumSize = textBoxMaximumSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserScrollVertical = true },
            Text = new TextOptions { Multiline = true },
        });
        textBox.TextSubmitted += text =>
        {
            // showImmediately: false -- created already minimized (queued in the Quest summary
            // count, opened later by clicking it), rather than popping up as an active window.
            notificationCenter.AddNotification(NotificationCategory.Quest, text, showImmediately: false, title: "New Quest");
            popup.Close();
        };
        popup.AddChild(textBox);

        return popup;
    }
}

public sealed record ShellContext(
    MapWindow MapWindow,
    NotificationCenter NotificationCenter,
    UiLayerStack Layers,
    UiInputController InputController,
    UiLayerHost LayerHost,
    MapClickCursorText MapClickCursorText)
{
    /// <summary>
    /// Must run before GameLoop's pause check reads MapWindow.IsPaused/Layers.IsMenuModeActive,
    /// and before EcsContext.Update -- not folded into the (later-running) Update below.
    /// InputController.Update is what processes the Space key that toggles MapWindow.IsPaused;
    /// NotificationCenter.Update is what drains a buffered NotificationRequestedEvent into a real
    /// System notification that calls OpenMenuWindow (see its own doc comment). Either one running
    /// after that pause check instead would mean the trigger and the actual pause landed on
    /// different frames -- one more full EcsContext.Update tick running after the player pressed
    /// Space, or after a blocking notification fired, before the world actually stops.
    /// </summary>
    public void PreSimulationUpdate()
    {
        InputController.Update();
        NotificationCenter.Update();
    }

    /// <summary>The window tree's own per-frame Update -- deliberately run after GameLoop's own EcsContext.Update, so windows reflect this frame's simulation results rather than last frame's.</summary>
    public void Update(GameTime gameTime)
    {
        LayerHost.Update(gameTime);
        MapClickCursorText.Update();
    }

    /// <summary>Every layer bottom to top, with the menu-mode dim -- see UiLayerHost.</summary>
    public void Draw(GameTime gameTime) => LayerHost.Draw(gameTime);
}
