using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Floors;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Content;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// CurrencyRowContent had no dedicated test coverage before it became an IElementContent (see
/// TODO.md's "Element footer" item) -- this covers its own Initialize/Reposition contract
/// directly, independent of whichever Window happens to host it (InventoryManagementWindow,
/// SecondaryInventoryWindow).
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CurrencyRowContentTests
{
    private const int EntityId = 1;

    private static (CurrencyRowContent Content, Window HostWindow) Build(float hostWidth = 100f)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<CurrencyElement>(() => new CurrencyElement(TestElementServices.For(windowService, fontService), spriteSheetService));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)));
        var contextMenuController = new ContextMenuController(new DropdownController(windowService, TestElementServices.RenderFor(windowService)));
        contextMenuController.Dropdowns.Initialize(new UiLayerStack());

        var content = new CurrencyRowContent(EntityId, TestInventoryServices.Over(componentManager, new ItemCatalog(), world, new EventBus()), world, contextMenuController, windowService, static () => null, new MapViewState());

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(hostWidth, CurrencyRowContent.Height), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.SetContent(content);
        hostWindow.Initialize();

        return (content, hostWindow);
    }

    [TestMethod]
    public void Initialize_NamesItselfAsTheHostWindowsDropTarget()
    {
        var (content, hostWindow) = Build();

        Assert.AreSame(content, hostWindow.DropTarget, "A drop anywhere on the row lands through its host window's DropTarget.");
    }

    [TestMethod]
    public void Initialize_SplitsHostContentWidthInHalf_GoldLeftCreditsRight()
    {
        var (_, hostWindow) = Build(hostWidth: 100f);

        var goldElement = hostWindow.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Gold);
        var creditsElement = hostWindow.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Credits);

        Assert.AreEqual(0f, goldElement.RelativePosition.X);
        Assert.AreEqual(hostWindow.ContentSize.X / 2f, goldElement.CurrentSize.X);
        Assert.AreEqual(hostWindow.ContentSize.X / 2f, creditsElement.RelativePosition.X);
        Assert.AreEqual(hostWindow.ContentSize.X - creditsElement.RelativePosition.X, creditsElement.CurrentSize.X);

        Assert.IsGreaterThan(0, goldElement.CurrentSize.Y, "Regression check: currency elements must have real, nonzero height (see Element.ComputeChildAvailableSize).");
    }

    [TestMethod]
    public void HostWindowResized_ReSplitsCurrencyElementsToNewWidth()
    {
        var (_, hostWindow) = Build(hostWidth: 100f);

        hostWindow.SetSize(new Vector2(200f, CurrencyRowContent.Height));

        var goldElement = hostWindow.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Gold);
        var creditsElement = hostWindow.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Credits);

        Assert.AreEqual(hostWindow.ContentSize.X / 2f, goldElement.CurrentSize.X);
        Assert.AreEqual(hostWindow.ContentSize.X / 2f, creditsElement.RelativePosition.X);
    }

    private const int PlayerEntityId = 10;
    private const int ShopEntityId = 11;

    /// <summary>
    /// Builds a row for rowEntityId, with world.PlayerEntityId fixed to PlayerEntityId and
    /// getSecondaryTargetEntityId fixed to secondaryTargetEntityId -- enough to drive
    /// BuildCurrencyContextMenu's own Give/Take decision (see CurrencyRowContent's own doc
    /// comment) without needing a real InventoryManagementWindow/ShopWindow around it. Unlike
    /// Build() above, registers CurrencyComponent and ShopComponent so real
    /// balance reads and shop checks have something to act on.
    /// </summary>
    private static (CurrencyElement GoldElement, ComponentManager ComponentManager, ContextMenuController ContextMenuController) BuildForGiveTake(int rowEntityId, int? secondaryTargetEntityId, EventBus? eventBus = null, MapViewState? mapViewState = null, TestAmountPrompt? amountPrompt = null, TestPlayerItemDrops? playerItemDrops = null)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<CurrencyElement>(() => new CurrencyElement(TestElementServices.For(windowService, fontService), spriteSheetService));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());

        var content = new CurrencyRowContent(rowEntityId, TestInventoryServices.Over(componentManager, new ItemCatalog(), world, eventBus ?? new EventBus(), amountPrompt: amountPrompt, playerItemDrops: playerItemDrops), world, contextMenuController, windowService, () => secondaryTargetEntityId, mapViewState ?? new MapViewState());

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(100f, CurrencyRowContent.Height), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.SetContent(content);
        hostWindow.Initialize();

        var goldElement = hostWindow.ChildElements.OfType<CurrencyElement>().Single(element => element.Type == CurrencyType.Gold);
        return (goldElement, componentManager, contextMenuController);
    }

    private const int TradePlayerEntityId = 14;
    private const int TradeShopEntityId = 15;
    private const int ChestEntityId = 13;

    private static MapViewState TradingState() =>
        new() { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };

    private static ShopComponent Shop() => new(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f);

    private static string[] LabelsOf(ContextMenuController contextMenu) =>
        contextMenu.IsOpen ? contextMenu.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf).ToArray() : [];

    private static int GoldOf(ComponentManager components, int entityId) =>
        components.GetPackedPool<CurrencyComponent>().TryGetReadonly(entityId, out var currency) ? currency.Gold : 0;

    /// <summary>Opens verb's amounts and presses the one labelled amount, through the menu's own rows.</summary>
    private static void Choose(CurrencyElement element, ContextMenuController contextMenu, string verb, string amount)
    {
        element.OnRightClicked!.Invoke(Point.Zero);
        var verbRow = contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == verb);
        verbRow.HandleClick(verbRow.Rectangle.Center);
        var amountRow = contextMenu.Dropdowns.OpenMenus.Last().ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == amount);
        amountRow.HandleClick(amountRow.Rectangle.Center);
    }

    [TestMethod]
    [DataRow(PlayerEntityId, null, false, "Drop")]
    [DataRow(PlayerEntityId, ChestEntityId, false, "Give,Drop")]
    [DataRow(ChestEntityId, ChestEntityId, false, "Take")]
    [DataRow(PlayerEntityId, ShopEntityId, true, "Add to trade,Give,Drop")]
    [DataRow(ShopEntityId, ShopEntityId, true, "Add to trade")]
    [DataRow(TradePlayerEntityId, null, true, "Remove from trade")]
    [DataRow(TradeShopEntityId, null, true, "Remove from trade")]
    public void EachRow_OffersOnlyWhatItsCurrencyCanDo(int rowEntityId, int? secondaryTargetEntityId, bool isTrading, string expectedLabels)
    {
        var (goldElement, components, contextMenu) = BuildForGiveTake(rowEntityId, secondaryTargetEntityId, mapViewState: isTrading ? TradingState() : null);
        components.Merge(ShopEntityId, Shop());
        components.Merge(rowEntityId, new CurrencyComponent(gold: 20, credits: 0));

        goldElement.OnRightClicked!.Invoke(Point.Zero);

        CollectionAssert.AreEqual(expectedLabels.Split(','), LabelsOf(contextMenu));
    }

    [TestMethod]
    [DataRow(PlayerEntityId, ChestEntityId, false, "Give", ChestEntityId)]
    [DataRow(ChestEntityId, ChestEntityId, false, "Take", PlayerEntityId)]
    [DataRow(PlayerEntityId, ShopEntityId, true, "Give", ShopEntityId)]
    [DataRow(PlayerEntityId, ShopEntityId, true, "Add to trade", TradePlayerEntityId)]
    [DataRow(ShopEntityId, ShopEntityId, true, "Add to trade", TradeShopEntityId)]
    [DataRow(TradePlayerEntityId, null, true, "Remove from trade", PlayerEntityId)]
    [DataRow(TradeShopEntityId, null, true, "Remove from trade", ShopEntityId)]
    public void EveryVerb_MovesTheAmountChosen(int rowEntityId, int? secondaryTargetEntityId, bool isTrading, string verb, int destinationEntityId)
    {
        var prompt = new TestAmountPrompt { Answer = 4 };
        var (goldElement, components, contextMenu) = BuildForGiveTake(rowEntityId, secondaryTargetEntityId, mapViewState: isTrading ? TradingState() : null, amountPrompt: prompt);
        components.Merge(ShopEntityId, Shop());
        components.Merge(rowEntityId, new CurrencyComponent(gold: 20, credits: 0));

        Choose(goldElement, contextMenu, verb, "Half (10)");
        Assert.AreEqual((10, 10), (GoldOf(components, rowEntityId), GoldOf(components, destinationEntityId)));

        Choose(goldElement, contextMenu, verb, "One");
        Assert.AreEqual((9, 11), (GoldOf(components, rowEntityId), GoldOf(components, destinationEntityId)));

        Choose(goldElement, contextMenu, verb, "Choose");
        Assert.AreEqual((5, 15), (GoldOf(components, rowEntityId), GoldOf(components, destinationEntityId)));

        Choose(goldElement, contextMenu, verb, "All");
        Assert.AreEqual((0, 20), (GoldOf(components, rowEntityId), GoldOf(components, destinationEntityId)));
    }

    [TestMethod]
    public void Drop_ArmsTheAmountChosen()
    {
        var drops = new TestPlayerItemDrops();
        var (goldElement, components, contextMenu) = BuildForGiveTake(PlayerEntityId, null, playerItemDrops: drops);
        components.Merge(PlayerEntityId, new CurrencyComponent(gold: 20, credits: 0));

        Choose(goldElement, contextMenu, "Drop", "Half (10)");

        Assert.AreEqual(ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Half), drops.ArmedDrops.Single().Drop);
    }

    [TestMethod]
    public void Drop_IsDisabled_WhereNothingCanBeDropped()
    {
        var (goldElement, components, contextMenu) = BuildForGiveTake(PlayerEntityId, null, playerItemDrops: new TestPlayerItemDrops { AcceptsDrops = false });
        components.Merge(PlayerEntityId, new CurrencyComponent(gold: 20, credits: 0));

        goldElement.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsFalse(contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Drop").Enabled);
    }

    [TestMethod]
    public void PartOfThePlayersGoldGivenToAShop_IsAnnouncedAsAGiftOfThatAmount()
    {
        var eventBus = new EventBus();
        var (goldElement, components, contextMenu) = BuildForGiveTake(PlayerEntityId, ShopEntityId, eventBus);
        components.Merge(PlayerEntityId, new CurrencyComponent(gold: 42, credits: 0));
        components.Merge(ShopEntityId, Shop());
        var published = new List<ShopDealCompletedEvent>();
        eventBus.Subscribe<ShopDealCompletedEvent>(published.Add);

        Choose(goldElement, contextMenu, "Give", "Half (21)");

        Assert.AreEqual((PlayerEntityId, ShopEntityId, 21, true), (published.Single().PlayerEntityId, published[0].ShopEntityId, published[0].PlayerOfferGold, published[0].ShopOfferIsEmpty));
        Assert.AreEqual(21, GoldOf(components, PlayerEntityId));
    }

    [TestMethod]
    public void GoldGivenToAnythingElse_IsNotAnnounced()
    {
        var eventBus = new EventBus();
        var (goldElement, components, contextMenu) = BuildForGiveTake(PlayerEntityId, ChestEntityId, eventBus);
        components.Merge(PlayerEntityId, new CurrencyComponent(gold: 42, credits: 0));
        var publishedCount = 0;
        eventBus.Subscribe<ShopDealCompletedEvent>(_ => publishedCount++);

        Choose(goldElement, contextMenu, "Give", "All");

        Assert.AreEqual((0, 42), (publishedCount, GoldOf(components, ChestEntityId)));
    }

    [TestMethod]
    public void AnEmptyChestsRow_ShowsTakeDisabled_AndEnablesItOnceItHoldsGold()
    {
        var (goldElement, components, contextMenu) = BuildForGiveTake(ChestEntityId, ChestEntityId);
        bool IsTakeEnabled()
        {
            goldElement.OnRightClicked!.Invoke(Point.Zero);
            return contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Take").Enabled;
        }

        Assert.IsFalse(IsTakeEnabled());
        components.Merge(ChestEntityId, new CurrencyComponent(gold: 3, credits: 0));
        Assert.IsTrue(IsTakeEnabled());
    }

    [TestMethod]
    [DataRow(KeyModifiers.None, false)]
    [DataRow(KeyModifiers.Control, false)]
    [DataRow(KeyModifiers.Shift, true)]
    public void ADragOffTheRow_CarriesTheAmountItsKeysCallFor(KeyModifiers modifiers, bool asksForAmount)
    {
        var (goldElement, _, _) = BuildForGiveTake(PlayerEntityId, null);
        goldElement.SetAmount(100001);

        Assert.IsTrue(goldElement.TryBeginContentDrag(Point.Zero, modifiers, out var start));

        var drag = (DragPayload)start.Payload;
        Assert.AreEqual(modifiers == KeyModifiers.Control ? TransferAmount.Half : TransferAmount.Whole, drag.Amount);
        Assert.AreEqual(asksForAmount, drag.AsksForAmount);
    }
}
