using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Floors;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>The Inventory window's "Sell junk" button: when it shows, what it says, and that it sells the same whichever tab is open.</summary>
[TestClass]
[DoNotParallelize]
public sealed class SellJunkButtonTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly ItemCatalog _catalog = new();
    private readonly MapViewState _mapViewState = new() { ReservedEntityIds = new ReservedEntityIds(3, 4) };
    private readonly World _world = TestWorlds.Create(new Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
    private readonly InventoryManagementWindow _window;

    public SellJunkButtonTests()
    {
        var fonts = TestFonts.Shared;
        var pool = TestElementPoolServiceFactory.Create(fonts);
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var contextMenu = TestElementPoolServiceFactory.CreateContextMenuController(pool, new UiLayerStack());
        pool.RegisterFactory(() => new InventoryItemStackCell(TestElementServices.For(pool, fonts), sprites));
        pool.RegisterFactory(() => new ShopItemStackCell(TestElementServices.For(pool, fonts), sprites));
        pool.RegisterFactory(() => new GridControl(TestElementServices.For(pool, fonts)));
        pool.RegisterFactory(() => new CurrencyElement(TestElementServices.For(pool, fonts), sprites));
        pool.RegisterFactory(() => new InventoryManagementWindow(TestElementServices.For(pool, fonts), TestInventoryServices.Over(_components, _catalog, _world, new EventBus()), _world, contextMenu, _mapViewState));

        _components.Merge(PlayerEntityId, new CurrencyComponent(gold: 123_456, credits: 0));
        _components.Merge(ShopEntityId, new ShopComponent(GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1f, sellMultiplier: 1f));
        _components.Merge(ShopEntityId, new CurrencyComponent(gold: 10_000, credits: 0));

        _window = pool.CreateElement<InventoryManagementWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(968, 400), DisplayMode = ElementDisplayMode.Fixed },
        });
        _window.Configure(PlayerEntityId, static () => null, static (_, _) => { }, static _ => { });
        _window.Initialize();
    }

    private uint Give(GameplayTag tag, int quantity = 1)
    {
        var item = new ItemDefinition(Guid.NewGuid(), "Test Item", null, "p", Color.White, Tags: [tag], Effects: [], GoldValue: 10);
        _catalog.Register(item);
        return InventoryActions.AddItem(_components, PlayerEntityId, item.Id, (ushort)quantity);
    }

    private void SetJunk(params uint[] stackInstanceIds) =>
        Assert.AreEqual(stackInstanceIds.Length, InventoryActions.SetJunk(_components, _catalog, PlayerEntityId, stackInstanceIds, isJunk: true, _world));

    private void Update() => _window.Update(new GameTime());

    private static IEnumerable<Element> DescendantsOf(Element element) => element.ChildElements.SelectMany(static child => DescendantsOf(child).Prepend(child));

    private Element CurrencyRow => DescendantsOf(_window).Single(static element => element is Window { DropTarget: CurrencyRowContent });

    private Button SellJunk => CurrencyRow.ChildElements.OfType<Button>().Single();

    private int PlayerGold => _components.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerEntityId).Gold;

    private int StackCount => _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(PlayerEntityId);

    [TestMethod]
    public void ItShowsOnlyWhileAShopIsOpen_AndTheAmountsStayPut()
    {
        Update();
        var amounts = AmountPlaces();
        Assert.IsFalse(SellJunk.IsVisible);

        _mapViewState.OpenShopEntityId = ShopEntityId;
        Update();
        Assert.IsTrue(SellJunk.IsVisible);
        CollectionAssert.AreEqual(amounts, AmountPlaces());
        Assert.IsTrue(amounts.All(place => place.Y == amounts[0].Y), "Large amounts still share the row.");

        _mapViewState.OpenShopEntityId = null;
        Update();
        Assert.IsFalse(SellJunk.IsVisible);

        Rectangle[] AmountPlaces() => [.. CurrencyRow.ChildElements.OfType<CurrencyElement>().Select(static element => element.Rectangle)];
    }

    [TestMethod]
    public void ItCountsAndPricesOnlyWhatTheOpenShopTakes_AsMarksChange()
    {
        var potion = Give(GameTags.ItemConsumablePotion);
        var otherPotion = Give(GameTags.ItemConsumablePotion);
        SetJunk(Give(GameTags.ItemConsumableScroll));
        _mapViewState.OpenShopEntityId = ShopEntityId;
        Update();
        Assert.AreEqual(("Sell junk", false), (SellJunk.Text, SellJunk.Enabled));

        SetJunk(potion);
        Update();
        StringAssert.StartsWith(SellJunk.Text, "Sell junk: 1 stack, ");
        Assert.IsTrue(SellJunk.Enabled);

        SetJunk(otherPotion);
        Update();
        StringAssert.StartsWith(SellJunk.Text, "Sell junk: 2 stacks, ");
    }

    [TestMethod]
    public void OnATabThatHidesTheJunk_ItSaysAndSellsTheSame()
    {
        SetJunk(Give(GameTags.ItemConsumablePotion, 3));
        Give(GameTags.ItemConsumableScroll);
        _mapViewState.OpenShopEntityId = ShopEntityId;
        Update();
        var label = SellJunk.Text;

        var scrollTab = DescendantsOf(_window).OfType<Button>().Single(static button => button.Text == TestGameplayTags.BuiltIn.GetDisplayName(GameTags.ItemConsumableScroll));
        scrollTab.HandleClick(scrollTab.ContentRectangle.Center);
        Update();
        Assert.AreEqual(label, SellJunk.Text);

        var goldBefore = PlayerGold;
        SellJunk.Press();
        Update();

        Assert.AreEqual(label, $"Sell junk: 1 stack, {PlayerGold - goldBefore}G");
        Assert.AreEqual(1, StackCount);
        Assert.AreEqual(("Sell junk", false), (SellJunk.Text, SellJunk.Enabled));
    }
}
