using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Effects;
using Game.Effects.Entries;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Death;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Lootboxes;
using Game.Modules.Shops.Components;
using Game.Spawning;
using Game.Tags;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.Content;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Presentation.UI.Looting;
using Presentation.UI.Shops;
using Presentation.UI.Trade;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>The rules between the item windows, driven through the entry points the rest of the UI calls: MapWindow's loot and shop clicks, a grid's item click, and an entity being destroyed.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemWindowCoordinatorTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;
    private const int CorpseEntityId = 2;
    private const int ShopEntityId = 3;
    private const int TradeOfferPlayerEntityId = 4;
    private const int TradeOfferShopEntityId = 5;
    private const int OtherContainerEntityId = 6;

    private static readonly Guid PotionItemId = Guid.NewGuid();

    private sealed record Harness(ItemWindowCoordinator Coordinator, MapWindow MapWindow, MapViewState MapViewState, Engine.ECS.Components.ComponentManager ComponentManager, UiLayerStack Layers, ItemCatalog ItemCatalog, ContextMenuController ContextMenuController, Game.Terrain.TerrainRegistry Terrain, PointerState PointerState, ItemHoverDetails HoverDetails, ComparisonWindowController ComparisonWindow, AmountPrompt AmountPrompt, BlueprintRegistry Definitions);

    private static Harness Build()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(
            PotionItemId, "Test Potion", null, "p", Color.Green, Tags: [GameTags.ItemConsumablePotion, GameTags.TargetingSelf],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, 60, null))));

        var mapHarness = TestMapWindows.Create(20, 20, 1, new Vector3Int(5, 5, 0), itemCatalog: itemCatalog);
        var world = mapHarness.World;
        var componentManager = mapHarness.ComponentManager;
        var mapViewState = mapHarness.MapViewState;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(TradeOfferPlayerEntityId, TradeOfferShopEntityId);

        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        foreach (var entityId in new[] { PlayerEntityId, ShopEntityId, TradeOfferPlayerEntityId, TradeOfferShopEntityId })
        {
            componentManager.Merge(entityId, new CurrencyComponent(gold: 0, credits: 0));
        }

        var fontService = TestFonts.Shared;
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var elementPool = TestGameElementPools.Create(fontService);
        elementPool.RegisterFactory(() => new NumericField(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new NumberEntryPopup(TestElementServices.For(elementPool, fontService)));
        var layers = new UiLayerStack();
        var pointerState = new PointerState();
        var tooltipController = new TooltipController();
        var cursorTextContent = new CursorTextContent(pointerState, fontService);
        var shellServices = new ShellServices(
            layers,
            mapViewState,
            TestMapCameras.Over(world),
            TestElementPoolServiceFactory.CreateContextMenuController(elementPool, layers),
            tooltipController,
            pointerState,
            cursorTextContent,
            new ItemHoverDetails(cursorTextContent),
            new ItemDetailsModeSetting(),
            new global::Presentation.UI.FloatingText.FloatingTextDisplay(),
            new global::Presentation.UI.Inventory.AmountPrompt(elementPool, layers, new Vector2(1920, 1080)),
            TestFrameKeys.DefaultGameActions);

        var eventBus = new EventBus();
        var inventoryServices = TestInventoryServices.Over(componentManager, itemCatalog, world, eventBus, shellServices.ItemHoverDetails);
        var definitions = new BlueprintRegistry();
        var entityNaming = EntityNaming.For(componentManager, definitions, itemCatalog);
        var healthView = new HealthView(componentManager, Game.Modules.Health.EntityBodyParts.For(componentManager, definitions), TestContent.Immunities);
        var terrain = new Game.Terrain.TerrainRegistry();
        var mapView = new MapViewQuery(world, componentManager, terrain, definitions, itemCatalog, new SimulationClock(), Game.Modules.Sight.SeesEverything.Instance);
        var contextMenuController = shellServices.ContextMenuController;

        elementPool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory<GridControl>(() => new GridControl(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory<TextDivider>(() => new TextDivider(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(elementPool, fontService), spriteSheetService));
        elementPool.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(elementPool, fontService), spriteSheetService));
        elementPool.RegisterFactory<TradeItemStackCell>(() => new TradeItemStackCell(TestElementServices.For(elementPool, fontService), spriteSheetService));
        elementPool.RegisterFactory<EmptyTradeSlotCell>(() => new EmptyTradeSlotCell(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory<CurrencyElement>(() => new CurrencyElement(TestElementServices.For(elementPool, fontService), spriteSheetService));
        elementPool.RegisterFactory<global::Presentation.UI.Targeting.TargetSchematicElement>(() => new global::Presentation.UI.Targeting.TargetSchematicElement(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory<EntityIconElement>(() => new EntityIconElement(TestElementServices.For(elementPool, fontService), spriteSheetService, mapView));
        elementPool.RegisterFactory<ItemDetailsWindow>(() => new ItemDetailsWindow(TestElementServices.For(elementPool, fontService), new EffectTextNames(TestGameplayTags.BuiltIn), inventoryServices.ActionStateView, TestActionStateViews.Previews(componentManager), world));
        elementPool.RegisterFactory<InventoryManagementWindow>(() => new InventoryManagementWindow(TestElementServices.For(elementPool, fontService), inventoryServices, world, contextMenuController, mapViewState));
        elementPool.RegisterFactory<SecondaryInventoryWindow>(() => new SecondaryInventoryWindow(TestElementServices.For(elementPool, fontService), inventoryServices, world, contextMenuController, mapViewState, entityNaming: entityNaming, healthView: healthView, actionSourceNaming: TestActionSources.Naming(terrain, entityKeys: componentManager.Keys)));
        elementPool.RegisterFactory<ShopWindow>(() => new ShopWindow(TestElementServices.For(elementPool, fontService), inventoryServices, world, contextMenuController, mapViewState, entityNaming: entityNaming));
        elementPool.RegisterFactory<TradeWindow>(() => new TradeWindow(TestElementServices.For(elementPool, fontService), inventoryServices, world, contextMenuController, mapViewState));

        var effectTextNames = new EffectTextNames(TestGameplayTags.BuiltIn);
        elementPool.RegisterFactory<ComparisonWindow>(() => new ComparisonWindow(TestElementServices.For(elementPool, fontService), effectTextNames));
        var detailsContents = new DetailsContentFactory(TestElementServices.For(elementPool, fontService), effectTextNames, inventoryServices.ActionStateView, TestActionStateViews.Previews(componentManager), world);
        var comparisonWindow = new ComparisonWindowController(elementPool, () => new Vector2(2000, 2000), shellServices.DetailsMode);
        comparisonWindow.Initialize(layers);

        tooltipController.Initialize(elementPool, layers);

        var lootboxCatalog = new LootboxCatalog(itemCatalog);
        var coordinator = new ItemWindowCoordinator(
            elementPool,
            shellServices,
            world,
            mapHarness.MapWindow,
            mapHarness.ActionTargetingController,
            inventoryServices.InventoryView,
            itemCatalog,
            lootboxCatalog,
            new LootCommands(componentManager, itemCatalog, world),
            new LootboxCommands(new LootboxOpener(componentManager, lootboxCatalog, itemCatalog, seed: 1)),
            mapViewState.ReservedEntityIds,
            comparisonWindow,
            detailsContents,
            TestPlayerSettings.NewPlacedWindows());

        return new Harness(coordinator, mapHarness.MapWindow, mapViewState, componentManager, layers, itemCatalog, contextMenuController, terrain, pointerState, shellServices.ItemHoverDetails, comparisonWindow, shellServices.AmountPrompt, definitions);
    }

    private static int? OpenSecondaryTarget(Harness harness) => harness.Coordinator.Inventory.GetSecondaryTargetEntityId!();

    [TestMethod]
    public void ClickingACorpse_WhileAShopIsOpen_ClosesTheShopAndOpensTheLoot()
    {
        var harness = Build();
        harness.Coordinator.OpenShop(ShopEntityId);
        Assert.AreEqual(ShopEntityId, harness.MapViewState.OpenShopEntityId, "Sanity check: the shop opened.");

        harness.Coordinator.OpenLoot(CorpseEntityId);

        Assert.IsNull(harness.MapViewState.OpenShopEntityId);
        Assert.AreEqual(CorpseEntityId, OpenSecondaryTarget(harness));
    }

    [TestMethod]
    public void ClickingAShop_WhileALootWindowIsOpen_ClosesTheLootAndOpensTheShop()
    {
        var harness = Build();
        harness.Coordinator.OpenLoot(CorpseEntityId);
        Assert.AreEqual(CorpseEntityId, OpenSecondaryTarget(harness), "Sanity check: the loot window opened.");

        harness.Coordinator.OpenShop(ShopEntityId);

        Assert.AreEqual(ShopEntityId, OpenSecondaryTarget(harness));
        Assert.AreEqual(ShopEntityId, harness.MapViewState.OpenShopEntityId);
    }

    [TestMethod]
    public void TheInventory_OpensWhereItWasLeft()
    {
        var harness = Build();

        TestWindowPlaces.AssertOpensWhereItWasLeft(harness.Coordinator.Inventory.OpenInventoryWindow, () => harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    [TestMethod]
    public void ATradeOrAComparison_MovingTheInventory_DoesNotChangeWhereItOpens()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        var inventory = harness.Coordinator.Inventory;
        inventory.OpenInventoryWindow();
        TestWindowPlaces.LeaveAt(inventory.PlayerInventoryWindow!, new Vector2(33, 44), inventory.PlayerInventoryWindow!.CurrentSize);
        var placement = inventory.PlayerInventoryWindow!.CapturePlacement();

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);
        Assert.AreNotEqual(placement, inventory.PlayerInventoryWindow!.CapturePlacement(), "Precondition: the comparison moves the window.");
        inventory.PlayerInventoryWindow!.Close();
        inventory.OpenInventoryWindow();
        Assert.AreEqual(placement, inventory.PlayerInventoryWindow!.CapturePlacement());

        harness.Coordinator.OpenShop(ShopEntityId);
        Assert.AreNotEqual(placement, inventory.PlayerInventoryWindow!.CapturePlacement(), "Precondition: the trade moves the window.");
        inventory.PlayerInventoryWindow!.Close();
        inventory.OpenInventoryWindow();
        Assert.AreEqual(placement, inventory.PlayerInventoryWindow!.CapturePlacement());
    }

    [TestMethod]
    public void EveryLootWindow_OpensWhereTheLastOneWasLeft()
    {
        var harness = Build();
        var (lootWindow, _) = OpenCorpseLoot(harness);
        TestWindowPlaces.LeaveAt(lootWindow, new Vector2(31, 47), lootWindow.CurrentSize);

        harness.Coordinator.OpenLoot(OtherContainerEntityId);

        Assert.AreEqual(OtherContainerEntityId, OpenSecondaryTarget(harness));
        Assert.AreEqual(new Vector2(31, 47), harness.Layers[UiLayer.DynamicHud].OfType<SecondaryInventoryWindow>().Single().RelativePosition);
    }

    [TestMethod]
    public void TheInventory_HasAPlaceOfItsOwnInATrade()
    {
        var harness = Build();
        var inventory = harness.Coordinator.Inventory;
        inventory.OpenInventoryWindow();
        TestWindowPlaces.LeaveAt(inventory.PlayerInventoryWindow!, new Vector2(33, 44), inventory.PlayerInventoryWindow!.CurrentSize);

        harness.Coordinator.OpenShop(ShopEntityId);
        TestWindowPlaces.LeaveAt(inventory.PlayerInventoryWindow!, new Vector2(55, 66), inventory.PlayerInventoryWindow!.CurrentSize);
        inventory.CloseIfOpen();

        inventory.OpenInventoryWindow();
        Assert.AreEqual(new Vector2(33, 44), inventory.PlayerInventoryWindow!.RelativePosition);
        TestWindowPlaces.LeaveAt(inventory.PlayerInventoryWindow!, new Vector2(77, 88), inventory.PlayerInventoryWindow!.CurrentSize);
        inventory.CloseIfOpen();

        harness.Coordinator.OpenShop(ShopEntityId);
        Assert.AreEqual(new Vector2(55, 66), inventory.PlayerInventoryWindow!.RelativePosition);
    }

    [TestMethod]
    public void ATradesWindows_OpenWhereTheyWereLeft_AndTheOthersKeepTheirPlaceInTheRow()
    {
        var harness = Build();
        var (shopWindow, _) = OpenShop(harness);
        var inventoryInRow = harness.Coordinator.Inventory.PlayerInventoryWindow!.CapturePlacement();
        var tradeInRow = OpenTradeWindow(harness).RelativePosition;
        TestWindowPlaces.LeaveAt(shopWindow, new Vector2(21, 23), shopWindow.CurrentSize);
        shopWindow.Close();

        (shopWindow, _) = OpenShop(harness);
        Assert.AreEqual(new Vector2(21, 23), shopWindow.RelativePosition);
        Assert.AreEqual(tradeInRow, OpenTradeWindow(harness).RelativePosition);
        Assert.AreEqual(inventoryInRow, harness.Coordinator.Inventory.PlayerInventoryWindow!.CapturePlacement());

        TestWindowPlaces.LeaveAt(OpenTradeWindow(harness), new Vector2(25, 27), OpenTradeWindow(harness).CurrentSize);
        shopWindow.Close();

        (shopWindow, _) = OpenShop(harness);
        Assert.AreEqual(new Vector2(21, 23), shopWindow.RelativePosition);
        Assert.AreEqual(new Vector2(25, 27), OpenTradeWindow(harness).RelativePosition);
    }

    [TestMethod]
    public void ResettingATradesWindows_PutsThemBackInTheRow_AndKeepsTheInventorysUsualPlace()
    {
        var harness = Build();
        var inventory = harness.Coordinator.Inventory;
        inventory.OpenInventoryWindow();
        TestWindowPlaces.LeaveAt(inventory.PlayerInventoryWindow!, new Vector2(33, 44), inventory.PlayerInventoryWindow!.CurrentSize);
        inventory.CloseIfOpen();
        var (shopWindow, _) = OpenShop(harness);

        foreach (var window in new Window[] { shopWindow, OpenTradeWindow(harness), inventory.PlayerInventoryWindow! })
        {
            var positionInRow = window.RelativePosition;
            var size = window.CurrentSize;
            TestWindowPlaces.LeaveAt(window, new Vector2(21, 23), size);

            TestWindowPlaces.ResetPlacement(window, harness.ContextMenuController);

            Assert.AreEqual(positionInRow, window.RelativePosition);
            Assert.AreEqual(size, window.CurrentSize);
        }

        inventory.CloseIfOpen();
        inventory.OpenInventoryWindow();
        Assert.AreEqual(new Vector2(33, 44), inventory.PlayerInventoryWindow!.RelativePosition);
    }

    [TestMethod]
    public void ResettingALootWindow_PutsItBesideTheInventoryWhereThatIsNow()
    {
        var harness = Build();
        harness.MapWindow.SetSize(new Vector2(2000, 2000));
        var (lootWindow, _) = OpenCorpseLoot(harness);
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var gap = lootWindow.RelativePosition - inventoryWindow.RelativePosition;
        Assert.IsLessThan(2000, lootWindow.Rectangle.Right + 10, "Precondition: there is room to move right without meeting the screen edge.");
        TestWindowPlaces.LeaveAt(lootWindow, new Vector2(31, 47), lootWindow.CurrentSize);
        inventoryWindow.SetRelativePosition(inventoryWindow.RelativePosition + new Vector2(10, 20));

        TestWindowPlaces.ResetPlacement(lootWindow, harness.ContextMenuController);

        Assert.AreEqual(gap, lootWindow.RelativePosition - inventoryWindow.RelativePosition);
    }

    [TestMethod]
    public void AnInventoryNarrowerThanUsual_SavedInATrade_IsAsNarrowInTheNext()
    {
        var harness = Build();
        harness.MapWindow.SetSize(new Vector2(4000, 2000));
        var (shopWindow, _) = OpenShop(harness);
        var tradeAndShopWidth = shopWindow.CurrentSize.X + OpenTradeWindow(harness).CurrentSize.X;
        shopWindow.Close();
        harness.MapWindow.SetSize(new Vector2(InventoryChrome.WindowWidth + tradeAndShopWidth, 2000));
        (shopWindow, _) = OpenShop(harness);
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var narrowedSize = inventoryWindow.CurrentSize;
        Assert.IsLessThan(InventoryChrome.WindowWidth, narrowedSize.X, "Precondition: the trade narrows the window.");
        TestWindowPlaces.LeaveAt(inventoryWindow, new Vector2(10, 20), narrowedSize + new Vector2(0, 50));
        shopWindow.Close();

        OpenShop(harness);

        var reopenedSize = harness.Coordinator.Inventory.PlayerInventoryWindow!.CurrentSize;
        Assert.AreEqual(narrowedSize.X, reopenedSize.X, 1f);
        Assert.AreEqual(narrowedSize.Y + 50, reopenedSize.Y, 1f);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnInventoryWidenedButNotMovedInATrade_DoesNotCoverTheTradeWindowInTheNext(bool hasRoomForItsWidth)
    {
        var harness = Build();
        harness.MapWindow.SetSize(new Vector2(4000, 2000));
        var (shopWindow, _) = OpenShop(harness);
        var tradeAndShopWidth = shopWindow.CurrentSize.X + OpenTradeWindow(harness).CurrentSize.X + 2 * WindowCascadePlacement.Gap;
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var widenedSize = inventoryWindow.CurrentSize + new Vector2(200, 50);
        inventoryWindow.SetSize(widenedSize);
        inventoryWindow.NotifyPlacedByUser(PlacementChange.Size);
        shopWindow.Close();
        harness.MapWindow.SetSize(new Vector2(widenedSize.X + tradeAndShopWidth - (hasRoomForItsWidth ? 0 : 150), 2000));

        (shopWindow, _) = OpenShop(harness);

        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var tradeWindow = OpenTradeWindow(harness);
        Assert.AreEqual(widenedSize.X - (hasRoomForItsWidth ? 0 : 150), inventory.CurrentSize.X, 1f);
        Assert.AreEqual(widenedSize.Y, inventory.CurrentSize.Y, 1f);
        Assert.IsLessThanOrEqualTo(tradeWindow.Rectangle.Left, inventory.Rectangle.Right);
        Assert.IsLessThanOrEqualTo(shopWindow.Rectangle.Left, tradeWindow.Rectangle.Right);

        TestWindowPlaces.ResetPlacement(inventory, harness.ContextMenuController);
        Assert.IsLessThanOrEqualTo(tradeWindow.Rectangle.Left, inventory.Rectangle.Right);
    }

    private static global::Presentation.UI.Trade.TradeWindow OpenTradeWindow(Harness harness) =>
        harness.Layers[UiLayer.DynamicHud].OfType<global::Presentation.UI.Trade.TradeWindow>().Single();

    [TestMethod]
    public void ClosingTheLootWindow_ClosesTheInventoryWithIt()
    {
        var harness = Build();
        var (lootWindow, _) = OpenCorpseLoot(harness);

        lootWindow.Close();

        Assert.IsNull(OpenSecondaryTarget(harness));
        Assert.IsNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void LootingTheOpenContainerAgain_ClosesTheInventoryWithIt()
    {
        var harness = Build();
        OpenCorpseLoot(harness);

        harness.Coordinator.OpenLoot(CorpseEntityId);

        Assert.IsNull(OpenSecondaryTarget(harness));
        Assert.IsNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    [TestMethod]
    public void ClosingTheInventory_ClosesTheLootWindowWithIt_AndBothOpenAgain()
    {
        var harness = Build();
        OpenCorpseLoot(harness);

        harness.Coordinator.Inventory.PlayerInventoryWindow!.Close();

        Assert.IsNull(OpenSecondaryTarget(harness));
        Assert.IsNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);

        harness.Coordinator.OpenLoot(CorpseEntityId);

        Assert.AreEqual(CorpseEntityId, OpenSecondaryTarget(harness));
        Assert.IsNotNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    [TestMethod]
    public void ClosingTheLootWindowWhileComparing_ClosesTheInventory_AndEndsTheComparison()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        var (lootWindow, _) = OpenCorpseLoot(harness);
        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);

        lootWindow.Close();

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void AnotherContainer_OrAShop_ReplacesTheLootWindow_AndTheSameInventoryStays()
    {
        var harness = Build();
        OpenCorpseLoot(harness);
        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var closedCount = 0;
        inventory.Closed += _ => closedCount++;

        harness.Coordinator.OpenLoot(ShopEntityId);
        Assert.AreEqual(ShopEntityId, OpenSecondaryTarget(harness));
        Assert.AreEqual(0, closedCount);

        harness.Coordinator.OpenShop(ShopEntityId);
        Assert.AreEqual(ShopEntityId, harness.MapViewState.OpenShopEntityId);
        Assert.AreEqual(0, closedCount);
    }

    [TestMethod]
    public void ALootedContainerThatIsGone_LeavesTheInventoryOpen()
    {
        var harness = Build();
        OpenCorpseLoot(harness);

        harness.Coordinator.ReleaseEntity(CorpseEntityId);

        Assert.IsNull(OpenSecondaryTarget(harness));
        Assert.IsNotNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    [TestMethod]
    public void ReleaseEntity_ForTheOpenShop_ClosesIt()
    {
        var harness = Build();
        harness.Coordinator.OpenShop(ShopEntityId);

        harness.Coordinator.ReleaseEntity(ShopEntityId);

        Assert.IsNull(harness.MapViewState.OpenShopEntityId);
        Assert.IsNull(OpenSecondaryTarget(harness));
    }

    [TestMethod]
    public void ReleaseEntity_ForTheItemShownInItemDetails_ClosesItemDetails()
    {
        var harness = Build();
        harness.Coordinator.OpenLoot(CorpseEntityId);
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.ItemDetails.Open(CorpseEntityId, stackInstanceId);
        Assert.AreEqual(CorpseEntityId, harness.Coordinator.ItemDetails.CurrentEntityId, "Sanity check: Item Details opened on the corpse's potion.");

        harness.Coordinator.ReleaseEntity(CorpseEntityId);

        Assert.IsNull(OpenSecondaryTarget(harness));
        Assert.IsNull(harness.Coordinator.ItemDetails.CurrentEntityId);
    }

    private static void ClickCellOf(Harness harness, uint stackInstanceId)
    {
        var cell = DescendantsOf(harness.Coordinator.Inventory.PlayerInventoryWindow!).OfType<InventoryItemStackCell>().Single(candidate => candidate.StackInstanceId == stackInstanceId);
        cell.HandleClick(cell.Rectangle.Center);
    }

    [TestMethod]
    public void SeveralSelected_AreCountedInPlaceOfTheItems_WithTheToolbarStillClearOfTheSearchBox()
    {
        var harness = Build();
        var first = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 5);
        InventoryActions.SplitStack(harness.ComponentManager, PlayerEntityId, first, TransferAmount.Exactly(2), new TestPlayerQuery(PlayerEntityId));
        harness.Coordinator.Inventory.OpenInventoryWindow();
        var window = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var toolbar = SelfAndDescendants(window).OfType<GridControl>().Single();
        string CountText() => toolbar.ChildElements.OfType<TextWindow>().First().OriginalText;

        harness.MapViewState.ItemSelection.SelectAll(PlayerEntityId, [first, 999]);
        window.Update(new GameTime());

        Assert.AreEqual("2 selected, 1 hidden", CountText());
        var searchBox = toolbar.ChildElements.OfType<TextBox>().Single();
        Assert.IsTrue(toolbar.ChildElements.Where(child => child != searchBox).All(child => child.Rectangle.Right <= searchBox.Rectangle.Left));

        harness.MapViewState.ItemSelection.Clear();
        window.Update(new GameTime());
        Assert.AreEqual("2 items", CountText());
    }

    [TestMethod]
    public void ClickingAnItem_WithComparisonDisarmed_SelectsItAndOpensNothing()
    {
        var harness = Build();
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.Inventory.OpenInventoryWindow();

        ClickCellOf(harness, stackInstanceId);

        Assert.IsTrue(harness.MapViewState.ItemSelection.IsSelected(PlayerEntityId, stackInstanceId));
        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
    }

    private static void Press(UiInputController controller, Point position)
    {
        controller.Update(new KeyboardState(), new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        controller.Update(new KeyboardState(), new MouseState(position.X, position.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
    }

    private static UiInputController Controller(Harness harness) =>
        TestUiInputController.Create(harness.Layers, new Vector2(2000, 2000), harness.ComponentManager, TestPlayerQuery.NoPlayer, new EventBus(), harness.ItemCatalog, contextMenuController: harness.ContextMenuController, mapViewState: harness.MapViewState);

    private static Harness BuildWithItemDetailsOpenOverACorpse()
    {
        var harness = Build();
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.OpenLoot(CorpseEntityId);
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.ItemDetails.Open(CorpseEntityId, stackInstanceId);
        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen, "Sanity check: Item Details opened on the corpse's potion.");
        return harness;
    }

    private static (SecondaryInventoryWindow Window, Window Grid) OpenCorpseLoot(Harness harness)
    {
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.OpenLoot(CorpseEntityId);
        var window = harness.Layers[UiLayer.DynamicHud].OfType<SecondaryInventoryWindow>().Single();
        var grid = window.ChildElements.OfType<Window>().Single(child => child.Content is InventoryGridContent);
        return (window, grid);
    }

    /// <summary>Gives the corpse count new items, each its own definition, so each is a cell of its own.</summary>
    private static List<uint> AddDifferentItems(Harness harness, int count, int entityId = CorpseEntityId)
    {
        var stackInstanceIds = new List<uint>();
        for (var index = 0; index < count; index++)
        {
            var itemId = Guid.NewGuid();
            harness.ItemCatalog.Register(new ItemDefinition(itemId, $"Trinket {itemId}", null, "t", Color.White, Tags: [], Effects: []));
            stackInstanceIds.Add(InventoryActions.AddItem(harness.ComponentManager, entityId, itemId, quantity: 1));
        }

        return stackInstanceIds;
    }

    private static void TakeFromCorpse(Harness harness, uint stackInstanceId) =>
        InventoryActions.MoveUnits(harness.ComponentManager, harness.ItemCatalog, CorpseEntityId, PlayerEntityId, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

    private static string HeaderText(SecondaryInventoryWindow window) =>
        window.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText.Contains('/')).OriginalText;

    private static int RowsShown(Window grid) =>
        (int)System.Math.Round(grid.CurrentSize.Y / (InventoryGridContent.CellSize.Y + InventoryGridContent.CellGap));

    private static string SlainByLine(SecondaryInventoryWindow window) =>
        window.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText.StartsWith("Slain by:")).OriginalText;

    /// <summary>The summary's lines, top to bottom.</summary>
    private static List<string> SummaryLines(SecondaryInventoryWindow window) =>
        [.. window.ChildElements.OfType<TextWindow>().Where(line => !line.OriginalText.Contains('/')).OrderBy(line => line.RelativePosition.Y).Select(line => line.OriginalText)];

    [TestMethod]
    public void AnOpenPilesWindow_IsNamedAfterItsOnlyItem_AndFollowsItsContents()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new SpawnRecordComponent(harness.Definitions.Register(Game.Blueprints.Objects.ItemPile.Definition), seed: 1));
        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 1);
        var (window, _) = OpenCorpseLoot(harness);
        CollectionAssert.AreEqual(new[] { "Test Potion" }, SummaryLines(window));

        var trinketStackId = AddDifferentItems(harness, count: 1).Single();
        window.Update(new GameTime());
        CollectionAssert.AreEqual(new[] { Game.Blueprints.Objects.ItemPile.Name }, SummaryLines(window));

        TakeFromCorpse(harness, trinketStackId);
        window.Update(new GameTime());
        CollectionAssert.AreEqual(new[] { "Test Potion" }, SummaryLines(window));
    }

    [TestMethod]
    public void ANameThatWraps_MovesTheGridDown_AndBackWhenItGoes()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new SpawnRecordComponent(harness.Definitions.Register(Game.Blueprints.Objects.ItemPile.Definition), seed: 1));
        var (window, grid) = OpenCorpseLoot(harness);
        var gridTop = grid.RelativePosition.Y;
        var windowHeight = window.CurrentSize.Y;
        var longNamedItemId = Guid.NewGuid();
        harness.ItemCatalog.Register(new ItemDefinition(longNamedItemId, string.Join(' ', Enumerable.Repeat("Everlasting", 20)), null, "t", Color.White, Tags: [], Effects: []));

        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, longNamedItemId, quantity: 1);
        window.Update(new GameTime());
        Assert.IsGreaterThan(gridTop, grid.RelativePosition.Y);
        Assert.AreEqual(grid.RelativePosition.Y - gridTop, window.CurrentSize.Y - windowHeight, 0.01f);

        AddDifferentItems(harness, count: 1);
        window.Update(new GameTime());
        Assert.AreEqual(gridTop, grid.RelativePosition.Y);
        Assert.AreEqual(windowHeight, window.CurrentSize.Y);
    }

    [TestMethod]
    public void SomethingDestroyedWhileItsWindowIsOpen_GainsItsDeathLines()
    {
        var harness = Build();
        var (window, _) = OpenCorpseLoot(harness);
        Assert.HasCount(1, SummaryLines(window));

        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(ActionSource.Admin, DiedAtFrame: 12));
        window.Update(new GameTime());

        Assert.HasCount(3, SummaryLines(window));
        Assert.AreEqual("Died at tick: 12", SummaryLines(window)[2]);
    }

    [TestMethod]
    public void ACorpseThatKilledItself_IsSlainBySelf()
    {
        var harness = Build();
        harness.ComponentManager.Keys.Issue(CorpseEntityId);
        var killer = ActionSource.FromEntity(harness.ComponentManager, harness.ComponentManager.Keys, CorpseEntityId, TestSources.NamingIn(harness.ComponentManager));
        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(killer, DiedAtFrame: 0));

        var (window, _) = OpenCorpseLoot(harness);

        Assert.AreEqual("Slain by: Self", SlainByLine(window));
    }

    [TestMethod]
    public void ACorpseKilledByTerrain_IsSlainByTheTerrainsName()
    {
        var harness = Build();
        var lavaId = harness.Terrain.Register(TestTerrain.Define("test:lava", "Lava", "", "~", default));
        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(ActionSource.FromTerrain(lavaId), DiedAtFrame: 0));

        var (window, _) = OpenCorpseLoot(harness);

        Assert.AreEqual("Slain by: Lava", SlainByLine(window));
    }

    private static Button TakeAllButton(SecondaryInventoryWindow window) =>
        window.ChildElements.OfType<Window>().Single(child => child.Content is CurrencyRowContent).ChildElements.OfType<Button>().Single();

    [TestMethod]
    public void ACorpsesFooterButton_ReadsLootAll_AndMovesEveryItemAndAllCurrencyToThePlayer()
    {
        var harness = Build();
        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 2);
        harness.ComponentManager.Merge(CorpseEntityId, new CurrencyComponent(gold: 7, credits: 3));
        var (window, _) = OpenCorpseLoot(harness);
        var button = TakeAllButton(window);
        Assert.AreEqual("Loot All", button.Text);
        Assert.IsTrue(button.Enabled);

        button.Press();
        window.Update(new GameTime());

        Assert.AreEqual(0, harness.ComponentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(CorpseEntityId));
        Assert.AreEqual(1, harness.ComponentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(PlayerEntityId));
        Assert.IsTrue(harness.ComponentManager.GetPackedPool<CurrencyComponent>().TryGetReadonly(PlayerEntityId, out var playerCurrency));
        Assert.AreEqual(7, playerCurrency.Gold);
        Assert.AreEqual(3, playerCurrency.Credits);
        Assert.IsFalse(button.Enabled, "Nothing is left to take.");
    }

    [TestMethod]
    public void AnAmountPastFourDigits_PutsEachCurrencyOnItsOwnRow_WithTheButtonBesideTheTopOne()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new CurrencyComponent(gold: 10000, credits: 3));
        var (window, grid) = OpenCorpseLoot(harness);
        var footer = window.ChildElements.OfType<Window>().Single(child => child.Content is CurrencyRowContent);
        var gold = footer.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Gold);
        var credits = footer.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Credits);
        var button = TakeAllButton(window);

        Assert.AreEqual(CurrencyRowContent.Height * 2, footer.CurrentSize.Y);
        Assert.AreEqual(gold.Rectangle.Bottom, credits.Rectangle.Top);
        Assert.AreEqual(gold.Rectangle.Top, button.Rectangle.Top);
        Assert.IsLessThanOrEqualTo(button.Rectangle.Left, gold.Rectangle.Right);
        Assert.IsLessThanOrEqualTo(footer.Rectangle.Top, grid.Rectangle.Bottom);
        Assert.IsLessThanOrEqualTo(window.Rectangle.Bottom, footer.Rectangle.Bottom);
    }

    [TestMethod]
    public void TakingALargeAmount_ReturnsTheAmountsToOneRow_AndShrinksTheWindow()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new CurrencyComponent(gold: 123456, credits: 3));
        var (window, grid) = OpenCorpseLoot(harness);
        var footer = window.ChildElements.OfType<Window>().Single(child => child.Content is CurrencyRowContent);
        var stackedHeight = window.CurrentSize.Y;
        var gridBottom = grid.Rectangle.Bottom;

        TakeAllButton(window).Press();
        window.Update(new GameTime());

        Assert.AreEqual(CurrencyRowContent.Height, footer.CurrentSize.Y);
        Assert.AreEqual(stackedHeight - CurrencyRowContent.Height, window.CurrentSize.Y);
        Assert.AreEqual(gridBottom, grid.Rectangle.Bottom);
        var gold = footer.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Gold);
        var credits = footer.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Credits);
        Assert.AreEqual(gold.Rectangle.Top, credits.Rectangle.Top);
    }

    [TestMethod]
    public void ALongSummaryLine_WrapsAndPushesTheLinesAndGridBelowItDown()
    {
        var harness = Build();
        var longTerrainId = harness.Terrain.Register(TestTerrain.Define("test:long", "A very long terrain name that cannot fit on one summary line at all", "", "~", default));
        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(ActionSource.FromTerrain(longTerrainId), DiedAtFrame: 0));

        var (window, grid) = OpenCorpseLoot(harness);

        var slainBy = window.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText.StartsWith("Slain by:"));
        var diedAt = window.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText.StartsWith("Died at tick:"));
        var header = window.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText.Contains('/') && !line.OriginalText.StartsWith("Slain by:"));
        Assert.IsGreaterThan(1, slainBy.TextLayout.LineCount);
        Assert.IsGreaterThanOrEqualTo(slainBy.Rectangle.Bottom, diedAt.Rectangle.Top);
        Assert.IsGreaterThanOrEqualTo(diedAt.Rectangle.Bottom, header.Rectangle.Top);
        Assert.IsGreaterThanOrEqualTo(header.Rectangle.Bottom, grid.Rectangle.Top);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALootWindowsItemMenu_OffersTake_ButNoTakeAllOfTheWholeContainer(bool isContainer)
    {
        var harness = Build();
        if (isContainer)
        {
            harness.ComponentManager.Merge(CorpseEntityId, new Game.Modules.Containers.Components.ContainerComponent());
        }

        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 4);
        var (_, grid) = OpenCorpseLoot(harness);
        var cell = grid.ChildElements.OfType<InventoryItemStackCell>().First(cell => cell.StackInstanceId != 0);

        cell.OnRightClicked!(cell.Rectangle.Center);

        var labels = harness.ContextMenuController.Menu.ChildElements.OfType<Button>().Select(button => MenuRows.LabelOf(button)).ToArray();
        CollectionAssert.AreEqual(new[] { "Compare", "Take" }, labels);
    }

    [TestMethod]
    public void AContainersFooterButton_ReadsTakeAll()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new Game.Modules.Containers.Components.ContainerComponent());

        var (window, _) = OpenCorpseLoot(harness);

        Assert.AreEqual("Take All", TakeAllButton(window).Text);
    }

    [TestMethod]
    public void ALootWindowHoldingOnlyAnUntradeableItem_DisablesItsFooterButton()
    {
        var harness = Build();
        var untradeableItemId = Guid.NewGuid();
        harness.ItemCatalog.Register(new ItemDefinition(untradeableItemId, "Bound", null, "b", Color.White, Tags: [], Effects: [], CanTrade: false));
        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, untradeableItemId, quantity: 1);

        var (window, _) = OpenCorpseLoot(harness);

        Assert.IsFalse(TakeAllButton(window).Enabled);
    }

    [TestMethod]
    public void ALootWindow_IsAsWideAsFiveColumns_AndCantBeResized()
    {
        var harness = Build();
        var (window, grid) = OpenCorpseLoot(harness);

        var fiveColumns = 5 * InventoryGridContent.CellSize.X + 4 * InventoryGridContent.CellGap;
        Assert.AreEqual(fiveColumns, grid.CurrentSize.X);
        Assert.AreEqual(fiveColumns, window.ContentSize.X);
        Assert.IsFalse(window.CanUserResize);
    }

    [TestMethod]
    public void ALootWindow_GainsARowWhenItsLastRowFills_AndLosesItOnceARowAndOneMoreEmpty()
    {
        var harness = Build();
        var (window, grid) = OpenCorpseLoot(harness);
        Assert.AreEqual(2, RowsShown(grid), "Sanity check: an empty corpse shows the two-row minimum.");

        var stackInstanceIds = AddDifferentItems(harness, 9);
        window.Update(new GameTime());
        Assert.AreEqual(2, RowsShown(grid), "Nine cells leave the second row a slot to drop into.");

        stackInstanceIds.AddRange(AddDifferentItems(harness, 1));
        window.Update(new GameTime());
        Assert.AreEqual(3, RowsShown(grid), "The tenth fills both rows, so a third opens.");

        TakeFromCorpse(harness, stackInstanceIds[^1]);
        window.Update(new GameTime());
        Assert.AreEqual(2, RowsShown(grid), "Back to nine, the third row and one more cell are empty.");
    }

    [TestMethod]
    public void ALootWindow_StopsAtFourRows_AndCountsItsStacksOutOfTwenty()
    {
        var harness = Build();
        var (window, grid) = OpenCorpseLoot(harness);

        AddDifferentItems(harness, 20);
        window.Update(new GameTime());

        Assert.AreEqual(4, RowsShown(grid));
        Assert.AreEqual("20/20", HeaderText(window));
    }

    [TestMethod]
    public void ALootWindow_ShowsEachStackOfOneItemInACellOfItsOwn()
    {
        var harness = Build();
        var potion = harness.ItemCatalog.Get(PotionItemId);
        InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 1);
        InventoryActions.AddItemWithOverride(harness.ComponentManager, CorpseEntityId, potion with { Name = "Odd Potion" }, quantity: 1);
        InventoryActions.AddItemWithOverride(harness.ComponentManager, CorpseEntityId, potion with { Name = "Odder Potion" }, quantity: 1);

        var (window, grid) = OpenCorpseLoot(harness);
        window.Update(new GameTime());

        Assert.AreEqual("3/20", HeaderText(window));
        Assert.HasCount(3, grid.ChildElements);
    }

    [TestMethod]
    public void AFullLootWindow_AddsNoEmptyRow_WhileOneWithRoomDoes()
    {
        var harness = Build();
        harness.ComponentManager.Merge(CorpseEntityId, new Game.Modules.Inventory.Components.InventoryStackCapacityBonusComponent(-10));
        AddDifferentItems(harness, 10);
        var (window, grid) = OpenCorpseLoot(harness);
        window.Update(new GameTime());

        Assert.AreEqual("10/10", HeaderText(window));
        Assert.AreEqual(2, RowsShown(grid), "Full: its two rows of cells, no empty row to drop into.");

        harness.ComponentManager.GetPackedPool<Game.Modules.Inventory.Components.InventoryStackCapacityBonusComponent>().Remove(CorpseEntityId);
        window.Update(new GameTime());

        Assert.AreEqual("10/20", HeaderText(window));
        Assert.AreEqual(3, RowsShown(grid), "Room for more: an empty row to drop into.");
    }

    [TestMethod]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(19)]
    [DataRow(20)]
    public void ALootWindowWithinFourRows_ShowsNoScrollbar_AndKeepsFiveColumns(int cellCount)
    {
        var harness = Build();
        AddDifferentItems(harness, cellCount);
        var (window, grid) = OpenCorpseLoot(harness);
        window.Update(new GameTime());
        window.Update(new GameTime());

        Assert.IsFalse(grid.ShowVerticalScrollbar);
        Assert.AreEqual(5, grid.ChildElements.Select(cell => cell.RelativePosition.X).Distinct().Count());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALootWindowPastFourRows_WidensByItsScrollbar_AndKeepsFiveColumns(bool filledBeforeOpening)
    {
        var harness = Build();
        if (filledBeforeOpening)
        {
            AddDifferentItems(harness, 23);
        }

        var (window, grid) = OpenCorpseLoot(harness);
        if (!filledBeforeOpening)
        {
            AddDifferentItems(harness, 23);
        }

        window.Update(new GameTime());
        window.Update(new GameTime());

        var fiveColumns = 5 * InventoryGridContent.CellSize.X + 4 * InventoryGridContent.CellGap;
        Assert.IsTrue(grid.ShowVerticalScrollbar);
        Assert.AreEqual(fiveColumns + global::UIEngine.UI.Chrome.WindowChrome.ScrollbarThickness, grid.CurrentSize.X);
        Assert.AreEqual(5, grid.ChildElements.Select(cell => cell.RelativePosition.X).Distinct().Count());
    }

    private static (ShopWindow Window, Window Grid) OpenShop(Harness harness)
    {
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.OpenShop(ShopEntityId);
        var window = harness.Layers[UiLayer.DynamicHud].OfType<ShopWindow>().Single();
        var grid = window.ChildElements.OfType<Window>().Single(child => child.Content is InventoryGridContent);
        return (window, grid);
    }

    private static float CardsWide(int count) => count * InventoryGridContent.CardWidth + (count - 1) * InventoryGridContent.CellGap;

    private static IEnumerable<Element> SelfAndDescendants(Element element) => element.ChildElements.SelectMany(SelfAndDescendants).Prepend(element);

    private static Toggle InventoryCardViewSwitch(Window inventoryWindow) => SelfAndDescendants(inventoryWindow).OfType<Toggle>().ElementAt(InventoryTabContent.CardViewToggleIndex);

    private static float SquaresWide(int count) => count * InventoryGridContent.CellSize.X + (count - 1) * InventoryGridContent.CellGap;

    [TestMethod]
    public void AShopWindow_HoldsTwoCardsAndAScrollbar_CountsItsStacksOutOfInfinity_AndCantBeResized()
    {
        var harness = Build();
        AddDifferentItems(harness, 3, ShopEntityId);
        var (window, grid) = OpenShop(harness);

        Assert.AreEqual(CardsWide(2), grid.CurrentSize.X);
        Assert.AreEqual(CardsWide(2) + global::UIEngine.UI.Chrome.WindowChrome.ScrollbarThickness + window.ContentInset.X, window.CurrentSize.X);
        Assert.AreEqual(5, RowsShown(grid));
        Assert.IsTrue(window.ChildElements.OfType<TextWindow>().Any(line => line.OriginalText == "3/∞"));
        Assert.IsFalse(window.CanUserResize);
        Assert.IsFalse(window.ChildElements.OfType<Toggle>().Any(), "The shop has no view switch of its own: the player's Inventory window switches both sides.");
    }

    [TestMethod]
    public void AShopWindow_PastTwelveRowsScrolls_AndItsScrollbarFitsTheWindowItKept()
    {
        var harness = Build();
        var (window, grid) = OpenShop(harness);
        var widthBefore = window.CurrentSize.X;

        AddDifferentItems(harness, 30, ShopEntityId);
        window.Update(new GameTime());

        Assert.AreEqual(12, RowsShown(grid));
        Assert.AreEqual(CardsWide(2) + global::UIEngine.UI.Chrome.WindowChrome.ScrollbarThickness, grid.CurrentSize.X);
        Assert.AreEqual(widthBefore, window.CurrentSize.X);
    }

    [TestMethod]
    public void TheInventoryWindowsSwitch_ShowsTheShopAsSquaresAcrossTheSameWidth()
    {
        var harness = Build();
        AddDifferentItems(harness, 3, ShopEntityId);
        var (window, grid) = OpenShop(harness);
        var widthBefore = window.CurrentSize.X;
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        inventoryWindow.Update(new GameTime());
        var inventoryCardViewSwitch = InventoryCardViewSwitch(inventoryWindow);

        inventoryCardViewSwitch.HandleClick(inventoryCardViewSwitch.Rectangle.Center);
        window.Update(new GameTime());

        var squares = grid.ChildElements.OfType<InventoryItemStackCell>().First().CurrentSize.X;
        var columns = (int)((grid.CurrentSize.X + InventoryGridContent.CellGap) / (squares + InventoryGridContent.CellGap));
        Assert.AreEqual(SquaresWide(columns), grid.CurrentSize.X);
        Assert.IsLessThanOrEqualTo(CardsWide(2), grid.CurrentSize.X);
        Assert.IsGreaterThan(CardsWide(2), SquaresWide(columns + 1), "As many squares as fit two cards' width.");
        Assert.AreEqual(widthBefore, window.CurrentSize.X);
        Assert.IsFalse(grid.ChildElements.OfType<ShopItemStackCell>().Any());
    }

    [TestMethod]
    public void TheInventoryWindow_HoldsAsManySquaresOrCardsARowAsFitBesideItsScrollbar()
    {
        var harness = Build();
        AddDifferentItems(harness, 600, PlayerEntityId);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        void AssertFirstRowIsFull(Func<int, float> widthOf)
        {
            var grid = SelfAndDescendants(inventoryWindow).Single(element => element.ChildElements.OfType<InventoryItemStackCell>().Any());
            var cellCount = grid.ChildElements.OfType<InventoryItemStackCell>().Count(cell => cell.RelativePosition.Y == 0);
            var roomBesideTheScrollbar = SelfAndDescendants(inventoryWindow).Single(element => element.ShowVerticalScrollbar).ContentSize.X;
            Assert.IsLessThanOrEqualTo(roomBesideTheScrollbar, widthOf(cellCount));
            Assert.IsGreaterThan(roomBesideTheScrollbar, widthOf(cellCount + 1));
        }

        inventoryWindow.Update(new GameTime());
        Assert.AreEqual(InventoryChrome.WindowWidth, inventoryWindow.CurrentSize.X);
        AssertFirstRowIsFull(SquaresWide);

        var cardViewSwitch = InventoryCardViewSwitch(inventoryWindow);
        cardViewSwitch.HandleClick(cardViewSwitch.Rectangle.Center);
        inventoryWindow.Update(new GameTime());
        AssertFirstRowIsFull(CardsWide);
    }

    [TestMethod]
    public void WhileShopping_TheInventoryWindowsCardViewSwitch_SwitchesBothSides()
    {
        var harness = Build();
        AddDifferentItems(harness, 3, ShopEntityId);
        var (window, grid) = OpenShop(harness);
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        inventoryWindow.Update(new GameTime());
        var inventoryCardViewSwitch = InventoryCardViewSwitch(inventoryWindow);
        Assert.IsTrue(inventoryCardViewSwitch.IsOn, "It shows the shop's Card view, not the inventory's own Icon view.");

        inventoryCardViewSwitch.HandleClick(inventoryCardViewSwitch.Rectangle.Center);
        window.Update(new GameTime());

        Assert.IsFalse(grid.ChildElements.OfType<ShopItemStackCell>().Any(), "The shop's side follows.");
        window.Close();
        inventoryWindow.Update(new GameTime());
        Assert.IsFalse(inventoryCardViewSwitch.IsOn, "Once the shop closes, the inventory's own Icon view again.");
    }

    [TestMethod]
    public void APressOnTheInventoryOrTheCorpseWindow_LeavesItemDetailsOpen()
    {
        var harness = BuildWithItemDetailsOpenOverACorpse();
        var controller = Controller(harness);
        var corpseWindow = harness.Layers[UiLayer.DynamicHud].OfType<SecondaryInventoryWindow>().Single();

        Press(controller, harness.Coordinator.Inventory.PlayerInventoryWindow!.Rectangle.Location + new Point(2, 2));
        Press(controller, corpseWindow.Rectangle.Location + new Point(2, 2));

        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void APressAwayFromEveryTiedWindow_ClosesItemDetails_AndOnlyIt()
    {
        var harness = BuildWithItemDetailsOpenOverACorpse();

        Press(Controller(harness), new Point(1990, 1990));

        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
        Assert.IsNotNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
        Assert.AreEqual(CorpseEntityId, OpenSecondaryTarget(harness));
    }

    private sealed class NoShopPricing : IItemShopPricingSource
    {
        public IReadOnlyList<TooltipRow>? ShopPricingRowsFor(in ItemHoverTarget target) => null;

        public (int Buy, int Sell)? ReferencePricesFor(in ItemHoverTarget target) => null;
    }

    /// <summary>Two potions in the player's inventory, the inventory open, and compare mode started on the first.</summary>
    private static (Harness Harness, uint AnchorStackId, uint OtherStackId) BuildComparingTwoPotions()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        var otherStack = new InventoryItemStackComponent(PotionItemId, 1);
        harness.ComponentManager.GetMultiPool<InventoryItemStackComponent>().Add(PlayerEntityId, otherStack);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.Inventory.PlayerInventoryWindow!.SetRelativePosition(new Vector2(0, 150));
        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);
        Assert.IsTrue(harness.Coordinator.ItemComparison.IsComparing, "Sanity check: a potion has an activator, so compare mode starts.");
        return (harness, anchorStackId, otherStack.StackInstanceId);
    }

    private static UiInputController ComparisonController(Harness harness) =>
        TestUiInputController.Create(
            harness.Layers, new Vector2(2000, 2000), harness.ComponentManager, TestPlayerQuery.NoPlayer, new EventBus(), harness.ItemCatalog,
            contextMenuController: harness.ContextMenuController, itemComparisonController: harness.Coordinator.ItemComparison,
            mapViewState: harness.MapViewState, inventoryWindowController: harness.Coordinator.Inventory);

    private static ItemHoverTarget PotionTarget(Harness harness, uint stackInstanceId) =>
        new(PlayerEntityId, stackInstanceId, harness.ItemCatalog.Get(PotionItemId));

    /// <summary>The player's grid hovering the potion stackInstanceId, as InventoryGridContent reports it each update.</summary>
    private static void HoverPotion(Harness harness, uint stackInstanceId) =>
        harness.HoverDetails.Hover(harness.Coordinator.Inventory, PotionTarget(harness, stackInstanceId), 1, new NoShopPricing());

    /// <summary>The player's grid hovering nothing.</summary>
    private static void EndHover(Harness harness) => harness.HoverDetails.EndHover(harness.Coordinator.Inventory);

    private static ComparisonWindow? OpenComparisonWindow(Harness harness) =>
        harness.Layers[UiLayer.DynamicHud].OfType<ComparisonWindow>().SingleOrDefault();

    /// <summary>The stack the Comparison window's right side shows, or null while it shows nothing.</summary>
    private static uint? ComparedStackId(Harness harness) => (OpenComparisonWindow(harness)?.Compared as ItemDetailsContent)?.StackInstanceId;

    [TestMethod]
    public void ClosingTheInventoryWindow_ClearsTheSelectedItem()
    {
        var harness = Build();
        var stackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        ClickCellOf(harness, stackId);
        Assert.IsTrue(harness.MapViewState.ItemSelection.IsSelected(PlayerEntityId, stackId));

        harness.Coordinator.Inventory.ToggleInventoryWindow();

        Assert.AreEqual(0, harness.MapViewState.ItemSelection.Count);
    }

    [TestMethod]
    public void Compare_ClosesItemDetails_AndOpensTheComparisonWindow_TheAnchorOnTheLeft_NothingOnTheRight()
    {
        var harness = Build();
        OpenItemDetailsOnAPlayerPotion(harness, out var stackInstanceId);

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, stackInstanceId);

        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
        var window = OpenComparisonWindow(harness);
        Assert.IsNotNull(window);
        Assert.AreEqual(stackInstanceId, (window.Baseline as ItemDetailsContent)?.StackInstanceId);
        Assert.IsNull(window.Compared);
        Assert.AreEqual(ItemComparisonController.EmptyComparedText, window.EmptyComparedText);
    }

    [TestMethod]
    public void WhileComparing_AHoverPreviewsAtOnce_AClickChooses_AndLeavingTheGridPutsTheChosenOneBack()
    {
        var (harness, anchorStackId, otherStackId) = BuildComparingTwoPotions();

        HoverPotion(harness, otherStackId);
        Assert.AreEqual(otherStackId, ComparedStackId(harness), "A hover shows at once, with no delay.");
        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen, "No details popup opens while comparing.");

        EndHover(harness);
        Assert.IsNull(ComparedStackId(harness), "Nothing was chosen, so the right side empties again.");

        HoverPotion(harness, otherStackId);
        harness.HoverDetails.Choose(PotionTarget(harness, otherStackId), new NoShopPricing());
        HoverPotion(harness, anchorStackId);
        Assert.AreEqual(anchorStackId, ComparedStackId(harness), "Crossing another cell previews it.");

        EndHover(harness);
        Assert.AreEqual(otherStackId, ComparedStackId(harness), "Leaving the grid puts the chosen one back.");
    }

    [TestMethod]
    public void AnotherGridHoveringNothing_LeavesThePreview()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();

        HoverPotion(harness, otherStackId);
        harness.HoverDetails.EndHover(new object());

        Assert.AreEqual(otherStackId, ComparedStackId(harness));
    }

    [TestMethod]
    public void AChosenItemWhoseStackGoes_IsLetGoAtTheNextHoverOut()
    {
        var (harness, anchorStackId, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);
        harness.HoverDetails.Choose(PotionTarget(harness, otherStackId), new NoShopPricing());

        InventoryActions.RemoveOneUnit(harness.ComponentManager, PlayerEntityId, otherStackId);
        HoverPotion(harness, anchorStackId);
        EndHover(harness);

        Assert.IsNull(ComparedStackId(harness));
        Assert.IsTrue(harness.Coordinator.ItemComparison.IsComparing);
    }

    [TestMethod]
    public void HoveringAnItemWithNoActivatorWhileComparing_PreviewsNothing_OnlyNamesIt_AndItsCellRefusesTheCursor()
    {
        var (harness, _, _) = BuildComparingTwoPotions();
        var trinket = new ItemDefinition(Guid.NewGuid(), "Trinket", null, "t", Color.White, Tags: [], Effects: []);
        harness.ItemCatalog.Register(trinket);
        var trinketStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, trinket.Id, quantity: 1);
        var target = new ItemHoverTarget(PlayerEntityId, trinketStackId, trinket);

        harness.HoverDetails.Hover(harness.Coordinator.Inventory, target, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());

        Assert.IsNull(ComparedStackId(harness));
        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
        var cell = DescendantsOf(harness.Coordinator.Inventory.PlayerInventoryWindow!).OfType<InventoryItemStackCell>().First();
        cell.CompareState = CellCompareState.Ineligible;
        Assert.IsTrue(new global::Presentation.Input.ComparisonInputHandler(harness.Coordinator.ItemComparison).IsInputRefusedAt(cell, Point.Zero));
    }

    [TestMethod]
    public void EscapeWhileComparing_EndsIt_AndClosesTheComparisonWindow_AndNothingElse()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);
        var controller = ComparisonController(harness);

        controller.Update(new KeyboardState(Keys.Escape), new MouseState());

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
        Assert.IsNotNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    [TestMethod]
    public void ARightPressWhileComparing_EndsIt_AndClosesTheComparisonWindow()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);
        var controller = ComparisonController(harness);

        controller.Update(new KeyboardState(), new MouseState(1990, 1990, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        controller.Update(new KeyboardState(), new MouseState(1990, 1990, 0, ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released));

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
    }

    [TestMethod]
    public void HoldingEscape_WhileComparing_ClosesEveryMenuWindowAndLeavesMenuMode()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);
        var controller = ComparisonController(harness);

        var escapeHeld = new KeyboardState(Keys.Escape);
        for (var frame = 0; frame < 40; frame++)
        {
            controller.Update(escapeHeld, new MouseState());
        }

        Assert.IsNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
        Assert.IsNull(OpenComparisonWindow(harness));
        Assert.IsNull(harness.Layers.BottommostMenuWindow, "No menu window may be left in a layer to draw the dim under.");
        Assert.IsFalse(harness.Layers.IsMenuModeActive, "Menu mode, and the game's pause with it, must end once every menu window has closed.");
    }

    [TestMethod]
    public void Comparing_PlacesTheInventoryAlongTheTop_Locked_AndPutsItBackExactly_AfterThePlayerMovedAndResizedIt()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        inventory.SetBounds(new Vector2(300, 420), inventory.CurrentSize + new Vector2(40, 60));
        var before = inventory.CapturePlacement();

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);

        Assert.AreEqual(ComparisonChrome.UsableArea(new Vector2(2000, 2000)).Top, inventory.AbsolutePosition.Y);
        Assert.IsFalse(inventory.CanUserMove);
        Assert.IsFalse(inventory.CanUserResize);
        Assert.AreEqual(inventory.AbsolutePosition.Y + inventory.CurrentSize.Y + ComparisonChrome.Gap, OpenComparisonWindow(harness)!.AbsolutePosition.Y, 1f);

        harness.Coordinator.ItemComparison.ClearComparison();

        Assert.AreEqual(before, inventory.CapturePlacement());
        Assert.IsTrue(inventory.CanUserMove);
        Assert.IsTrue(inventory.CanUserResize);
    }

    [TestMethod]
    public void Comparing_WithLootOpen_PutsBothInOneRow_AndClosingTheLoot_KeepsTheComparisonAndTheInventorysPlace()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        var (lootWindow, _) = OpenCorpseLoot(harness);
        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;
        var inventoryBefore = inventory.CapturePlacement();

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);

        Assert.AreEqual(inventory.AbsolutePosition.Y, lootWindow.AbsolutePosition.Y);
        Assert.AreEqual(inventory.AbsolutePosition.X + inventory.CurrentSize.X + ComparisonChrome.Gap, lootWindow.AbsolutePosition.X, 1f);
        var inventoryWhileComparing = inventory.CapturePlacement();

        harness.Coordinator.ReleaseEntity(CorpseEntityId);

        Assert.IsTrue(harness.Coordinator.ItemComparison.IsComparing);
        Assert.AreEqual(inventoryWhileComparing, inventory.CapturePlacement());

        harness.Coordinator.ItemComparison.ClearComparison();

        Assert.AreEqual(inventoryBefore, inventory.CapturePlacement());
    }

    [TestMethod]
    public void ATrade_NarrowsTheInventorySoNothingCoversIt_AndItOpensAtItsUsualWidthAfter()
    {
        var harness = Build();
        harness.MapWindow.SetSize(new Vector2(4000, 2000));
        var (roomyShopWindow, _) = OpenShop(harness);
        var tradeAndShopWidth = roomyShopWindow.CurrentSize.X + harness.Layers[UiLayer.DynamicHud].OfType<global::Presentation.UI.Trade.TradeWindow>().Single().CurrentSize.X;
        roomyShopWindow.Close();
        harness.MapWindow.SetSize(new Vector2(InventoryChrome.WindowWidth + tradeAndShopWidth, 2000));

        OpenShop(harness);
        var tradeWindow = harness.Layers[UiLayer.DynamicHud].OfType<global::Presentation.UI.Trade.TradeWindow>().Single();
        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;

        Assert.IsLessThan(InventoryChrome.WindowWidth, inventory.CurrentSize.X);
        Assert.IsLessThanOrEqualTo(tradeWindow.AbsolutePosition.X, inventory.AbsolutePosition.X + inventory.CurrentSize.X);

        tradeWindow.Close();
        harness.Coordinator.Inventory.OpenInventoryWindow();

        Assert.AreEqual(InventoryChrome.WindowWidth, harness.Coordinator.Inventory.PlayerInventoryWindow!.CurrentSize.X);
    }

    [TestMethod]
    public void Comparing_WithAShopOpen_KeepsTheWindowsInTheirOrder_InventoryThenTradeThenShop()
    {
        var harness = Build();
        var anchorStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        var (shopWindow, _) = OpenShop(harness);
        var tradeWindow = harness.Layers[UiLayer.DynamicHud].OfType<global::Presentation.UI.Trade.TradeWindow>().Single();
        var inventory = harness.Coordinator.Inventory.PlayerInventoryWindow!;

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, anchorStackId);

        Assert.IsLessThan(tradeWindow.AbsolutePosition.X, inventory.AbsolutePosition.X);
        Assert.IsLessThan(shopWindow.AbsolutePosition.X, tradeWindow.AbsolutePosition.X);
        Assert.AreEqual(inventory.AbsolutePosition.Y, tradeWindow.AbsolutePosition.Y);
        Assert.AreEqual(inventory.AbsolutePosition.Y, shopWindow.AbsolutePosition.Y);
    }

    [TestMethod]
    public void ClosingTheWindowHoldingTheAnchor_EndsTheComparison()
    {
        var (harness, _, _) = BuildComparingTwoPotions();

        harness.Coordinator.Inventory.PlayerInventoryWindow!.Close();

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
    }

    [TestMethod]
    public void ComparingACorpsesItem_EndsWhenTheCorpseIsReleased_AndTheInventoryStays()
    {
        var harness = Build();
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.OpenLoot(CorpseEntityId);
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, CorpseEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.ItemComparison.Arm(CorpseEntityId, stackInstanceId);
        Assert.IsTrue(harness.Coordinator.ItemComparison.IsComparing);

        harness.Coordinator.ReleaseEntity(CorpseEntityId);

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
        Assert.IsNotNull(harness.Coordinator.Inventory.PlayerInventoryWindow);
    }

    private static IEnumerable<Element> DescendantsOf(Element element)
    {
        foreach (var child in element.ChildElements)
        {
            yield return child;
            foreach (var descendant in DescendantsOf(child))
            {
                yield return descendant;
            }
        }
    }

    private static ItemDetailsWindow OpenItemDetailsOnAPlayerPotion(Harness harness, out uint stackInstanceId)
    {
        stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.Coordinator.ItemDetails.Open(PlayerEntityId, stackInstanceId);
        return harness.Layers[UiLayer.DynamicHud].OfType<ItemDetailsWindow>().Single();
    }

    [TestMethod]
    public void ItemDetails_OpensBelowAndRightOfTheCursor_WithNoTitleBar()
    {
        var harness = Build();
        harness.MapWindow.SetSize(new Vector2(4000, 4000));
        harness.PointerState.CursorPosition = new Point(300, 200);

        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);

        Assert.IsGreaterThan(300f, window.RelativePosition.X);
        Assert.IsGreaterThan(200f, window.RelativePosition.Y);
        Assert.IsFalse(window.ShowHeader);
    }

    [TestMethod]
    public void ItemDetails_PointerOverNeitherItsItemNorItself_StaysForAMomentThenCloses()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);
        harness.PointerState.HoveredElement = null;

        window.Update(new GameTime());
        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen, "The pointer may cross the gap to the popup.");

        for (var frame = 0; frame < 60 && harness.Coordinator.ItemDetails.IsOpen; frame++)
        {
            window.Update(new GameTime());
        }

        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
    }

    private static IEnumerable<string> ButtonLabels(ItemDetailsWindow window) =>
        DescendantsOf(window).OfType<Button>().Select(ButtonContent.TextOf);

    [TestMethod]
    public void ItemDetails_ForAComparableStack_HasCompareAndTheModeButton_AndNoStopComparison()
    {
        var harness = Build();

        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);

        CollectionAssert.AreEquivalent(new[] { "Compare", "Advanced" }, ButtonLabels(window).ToArray());
    }

    [TestMethod]
    public void TheButtons_SitOnTheNameRow_RightOfTheName()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);
        var name = harness.ItemCatalog.Get(PotionItemId).Name;

        foreach (var button in DescendantsOf(window).OfType<Button>())
        {
            var row = button.ParentElement!;
            var nameLine = row.ChildElements.OfType<TextWindow>().Single(line => line.OriginalText == name);
            Assert.IsGreaterThanOrEqualTo(nameLine.Rectangle.Right, button.Rectangle.Left, $"{ButtonContent.TextOf(button)} overlaps the name.");
        }
    }

    [TestMethod]
    public void TheButtons_AreInsideTheWindow_WhenTheInventoryIsWiderThanItCanBe()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);
        Assert.IsGreaterThan(window.CurrentSize.X, harness.Coordinator.Inventory.PlayerInventoryWindow!.CurrentSize.X);

        foreach (var button in DescendantsOf(window).OfType<Button>())
        {
            Assert.IsLessThan(window.Rectangle.Right, button.Rectangle.Right, ButtonContent.TextOf(button));
        }
    }

    [TestMethod]
    public void TheModeButton_SwitchesToTheModeItNames_AndTheChoiceSurvivesReopening()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);
        Assert.AreEqual(DetailsMode.Simple, window.ShownMode);

        var modeButton = DescendantsOf(window).OfType<Button>().Single(button => ButtonContent.TextOf(button) == "Advanced");
        modeButton.HandleClick(modeButton.Rectangle.Center);
        window.Update(new GameTime());

        Assert.AreEqual(DetailsMode.Advanced, window.ShownMode);
        CollectionAssert.AreEquivalent(new[] { "Compare", "Simple" }, ButtonLabels(window).ToArray());

        harness.Coordinator.ItemDetails.Close();
        var reopened = OpenItemDetailsOnAPlayerPotion(harness, out _);
        Assert.AreEqual(DetailsMode.Advanced, reopened.ShownMode);
    }

    [TestMethod]
    public void Comparing_KeepsTheChosenMode_OnBothSides()
    {
        var harness = Build();
        harness.Coordinator.ItemDetailsMode.Toggle();
        OpenItemDetailsOnAPlayerPotion(harness, out var stackInstanceId);

        harness.Coordinator.ItemComparison.Arm(PlayerEntityId, stackInstanceId);

        Assert.AreEqual(DetailsMode.Advanced, OpenComparisonWindow(harness)!.ShownMode);
    }

    [TestMethod]
    public void TheComparisonWindow_HasStopComparisonAndTheModeButton_AndStopComparisonEndsIt()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);
        var window = OpenComparisonWindow(harness)!;

        var buttons = DescendantsOf(window).OfType<Button>().ToList();
        CollectionAssert.AreEquivalent(new[] { ComparisonWindow.StopComparisonLabel, "Advanced" }, buttons.Select(ButtonContent.TextOf).ToArray(), "Neither side has buttons of its own.");

        var stop = buttons.Single(button => ButtonContent.TextOf(button) == ComparisonWindow.StopComparisonLabel);
        stop.HandleClick(stop.Rectangle.Center);

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
        Assert.IsNull(harness.MapViewState.CompareRequiredActivatorType);
    }

    private static ItemDragDetailsDismissal DragDismissal(Harness harness) => new(harness.Coordinator, harness.HoverDetails);

    [TestMethod]
    public void StartingToDragAnItem_WhileComparing_EndsTheComparison_AndClosesTheComparisonWindow()
    {
        var (harness, _, otherStackId) = BuildComparingTwoPotions();
        HoverPotion(harness, otherStackId);

        DragDismissal(harness).OnDragStarted(new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: otherStackId, OriginEntityId: PlayerEntityId));

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
        Assert.IsNull(harness.MapViewState.CompareRequiredActivatorType);
    }

    [TestMethod]
    public void StartingToDragAnItem_ClosesItemDetails()
    {
        var harness = Build();
        OpenItemDetailsOnAPlayerPotion(harness, out var stackInstanceId);

        DragDismissal(harness).OnDragStarted(new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: PlayerEntityId));

        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void StartingToDragCurrencyOrAnAction_LeavesTheComparisonAlone()
    {
        var (harness, _, _) = BuildComparingTwoPotions();
        var dismissal = DragDismissal(harness);

        dismissal.OnDragStarted(new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: PlayerEntityId));
        dismissal.OnDragStarted(new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: BuiltInActionIds.Heal));

        Assert.IsTrue(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNotNull(OpenComparisonWindow(harness));
        Assert.IsFalse(harness.HoverDetails.IsPopupHeldBack);
    }

    [TestMethod]
    public void WhileAnItemIsDragged_AHoverOpensNoItemDetails_UntilTheDragEnds()
    {
        var harness = Build();
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);
        harness.Coordinator.Inventory.OpenInventoryWindow();
        var payload = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: PlayerEntityId);
        var target = new ItemHoverTarget(PlayerEntityId, stackInstanceId, harness.ItemCatalog.Get(PotionItemId));
        var dismissal = DragDismissal(harness);

        dismissal.OnDragStarted(payload);
        harness.HoverDetails.Hover(this, target, HoverDelays.FramesFor(HoverActionDelay.Delayed), new NoShopPricing());
        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);

        dismissal.OnDragEnded(payload);
        harness.HoverDetails.Hover(this, target, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());
        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void ItemDetails_PointerOverItsOwnContent_StaysOpen()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out _);
        harness.PointerState.HoveredElement = window.ChildElements.First();

        window.Update(new GameTime());

        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void ItemDetails_PointerOverItsItemsCell_StaysOpen()
    {
        var harness = Build();
        var window = OpenItemDetailsOnAPlayerPotion(harness, out var stackInstanceId);
        var cell = DescendantsOf(harness.Coordinator.Inventory.PlayerInventoryWindow!).OfType<InventoryItemStackCell>().Single(candidate => candidate.StackInstanceId == stackInstanceId);
        harness.PointerState.HoveredElement = cell;

        window.Update(new GameTime());

        Assert.IsTrue(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void WhileComparing_ADelayedHoverOnAnItemThatCantBeCompared_OpensNoItemDetails()
    {
        var (harness, _, _) = BuildComparingTwoPotions();
        var trinket = new ItemDefinition(Guid.NewGuid(), "Trinket", null, "t", Color.White, Tags: [], Effects: []);
        harness.ItemCatalog.Register(trinket);
        var trinketStackId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, trinket.Id, quantity: 1);
        var target = new ItemHoverTarget(PlayerEntityId, trinketStackId, trinket);

        for (var frame = 1; frame <= HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2; frame++)
        {
            harness.HoverDetails.Hover(harness.Coordinator.Inventory, target, frame, new NoShopPricing());
        }

        Assert.IsFalse(harness.Coordinator.ItemDetails.IsOpen);
    }

    [TestMethod]
    public void ReleaseEntity_ForTheAnchorsHolder_EndsTheComparison()
    {
        var (harness, _, _) = BuildComparingTwoPotions();

        harness.Coordinator.ItemComparison.ReleaseEntity(PlayerEntityId);

        Assert.IsFalse(harness.Coordinator.ItemComparison.IsComparing);
        Assert.IsNull(OpenComparisonWindow(harness));
    }

    private static void HoldEscape(Harness harness)
    {
        var controller = Controller(harness);
        controller.Update(new KeyboardState(), new MouseState());
        for (var frame = 0; frame < 120; frame++)
        {
            controller.Update(new KeyboardState(Keys.Escape), new MouseState());
        }

        controller.Update(new KeyboardState(), new MouseState());
    }

    [TestMethod]
    [DataRow(typeof(TradeWindow), false)]
    [DataRow(typeof(ShopWindow), false)]
    [DataRow(typeof(InventoryManagementWindow), false)]
    [DataRow(typeof(TradeWindow), true)]
    [DataRow(typeof(ShopWindow), true)]
    [DataRow(typeof(InventoryManagementWindow), true)]
    public void HoldingEscapeDuringATrade_LeavesMenuMode_WhicheverWindowIsInFront(Type frontWindowType, bool submenuWasOpened)
    {
        var harness = Build();
        InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 4);
        InventoryActions.AddItem(harness.ComponentManager, TradeOfferPlayerEntityId, PotionItemId, quantity: 4);
        harness.Coordinator.OpenShop(ShopEntityId);
        Assert.IsTrue(harness.Layers.IsMenuModeActive);
        foreach (var window in harness.Layers[UiLayer.DynamicHud].ToArray())
        {
            window.Update(new GameTime());
        }

        harness.Layers.RaiseToFront(harness.Layers[UiLayer.DynamicHud].Single(window => window.GetType() == frontWindowType));
        if (submenuWasOpened)
        {
            harness.ContextMenuController.Open(new Vector2(10, 10), [DropdownOption.Opening("Drop", [new DropdownOption("One", null, true, static () => { })])]);
            var row = harness.ContextMenuController.Dropdowns.Menu.ChildElements.OfType<Button>().Single();
            row.HandleClick(row.Rectangle.Center);
            Assert.HasCount(2, harness.ContextMenuController.Dropdowns.OpenMenus);
        }

        HoldEscape(harness);

        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].Any(window => window is Window { CanUserClose: true }), "Every window closed.");
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void WhileAnAmountIsAsked_HoveringOpensNoDetails_AndAPressInAnotherWindowClosesOnlyThePrompt()
    {
        var harness = Build();
        harness.Coordinator.Inventory.OpenInventoryWindow();
        harness.AmountPrompt.Ask(new NumberEntryRequest("Test Potion", "Drop", 1, 5), static _ => Assert.Fail("Nothing was accepted."));
        Assert.IsTrue(harness.HoverDetails.IsPopupHeldBack);
        var inventoryWindow = harness.Coordinator.Inventory.PlayerInventoryWindow!;

        Press(Controller(harness), new Point(inventoryWindow.Rectangle.Left + 3, inventoryWindow.Rectangle.Bottom - 3));

        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].OfType<NumberEntryPopup>().Any());
        Assert.IsFalse(harness.HoverDetails.IsPopupHeldBack);
        Assert.AreSame(inventoryWindow, harness.Coordinator.Inventory.PlayerInventoryWindow);
    }
}
