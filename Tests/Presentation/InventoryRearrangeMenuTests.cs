using Engine.ECS.Components;
using Engine.Math;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.Input.DragDrop;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>"Split" and "Combine" on the player's own cells: when each is offered, and what it does.</summary>
[TestClass]
[DoNotParallelize]
public sealed class InventoryRearrangeMenuTests
{
    private const int PlayerEntityId = 1;
    private const int CorpseEntityId = 2;
    private static readonly Guid PotionItemId = Guid.NewGuid();
    private static readonly Guid BoundItemId = Guid.NewGuid();

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly TestPlayerQuery _player = new(PlayerEntityId);
    private ContextMenuController _contextMenu = null!;

    private Window ShowGrid(int entityId)
    {
        var fonts = TestFonts.Shared;
        var pool = TestElementPoolServiceFactory.Create(fonts);
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        pool.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(pool, fonts), sprites));
        pool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(pool, fonts)));
        _contextMenu = TestElementPoolServiceFactory.CreateContextMenuController(pool, new UiLayerStack());

        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: []));
        itemCatalog.Register(new ItemDefinition(BoundItemId, "Test Keepsake", null, "k", Color.White, Tags: [], Effects: []) { CanTrade = false });
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var grid = new InventoryGridContent(world, TestInventoryServices.Over(_components, itemCatalog, world), pool, _contextMenu, entityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, new MapViewState(), static (_, _) => { }, static (_, _) => { }, static _ => { });
        var hostWindow = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.Initialize();
        grid.Initialize(hostWindow);
        grid.Update(new GameTime());
        return hostWindow;
    }

    private string[] OpenMenuOn(int entityId, uint stackInstanceId)
    {
        CellOf(ShowGrid(entityId), stackInstanceId).OnRightClicked!(Point.Zero);
        return _contextMenu.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf).ToArray();
    }

    private static InventoryItemStackCell CellOf(Window grid, uint stackInstanceId) =>
        grid.ChildElements.OfType<InventoryItemStackCell>().Single(cell => cell.StackInstanceId == stackInstanceId);

    private Button Row(string label) => _contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == label);

    [TestMethod]
    public void AStackOfSeveral_OffersSplit_AndCombineOnceThereIsAnEqualOne()
    {
        var stack = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, 20);
        var before = OpenMenuOn(PlayerEntityId, stack);
        CollectionAssert.Contains(before, "Split");
        CollectionAssert.DoesNotContain(before, "Combine");

        InventoryActions.SplitStack(_components, PlayerEntityId, stack, TransferAmount.Exactly(5), _player);
        InventoryActions.SplitStack(_components, PlayerEntityId, stack, TransferAmount.Exactly(5), _player);
        CollectionAssert.Contains(OpenMenuOn(PlayerEntityId, stack), "Combine");
        Row("Combine").HandleClick(Row("Combine").Rectangle.Center);

        var stacks = _components.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, stacks.CountForEntity(PlayerEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(stacks, PlayerEntityId, stack, out var combined) && combined.Quantity == 20);
    }

    [TestMethod]
    public void AStackOfOne_OffersNoSplit_AndAnItemThatCannotBeTradedStillDoes()
    {
        CollectionAssert.DoesNotContain(OpenMenuOn(PlayerEntityId, InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, 1)), "Split");
        CollectionAssert.Contains(OpenMenuOn(PlayerEntityId, InventoryActions.AddItem(_components, PlayerEntityId, BoundItemId, 4)), "Split");
    }

    [TestMethod]
    public void ACorpsesStack_OffersNeither()
    {
        var stack = InventoryActions.AddItem(_components, CorpseEntityId, PotionItemId, 20);
        InventoryActions.SplitStack(_components, CorpseEntityId, stack, TransferAmount.Exactly(5), _player);

        var labels = OpenMenuOn(CorpseEntityId, stack);

        CollectionAssert.DoesNotContain(labels, "Split");
        CollectionAssert.DoesNotContain(labels, "Combine");
    }

    [TestMethod]
    public void AStackInUse_ShowsSplitDisabled()
    {
        var stack = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, 20);
        _components.Merge(PlayerEntityId, new PendingItemActivationComponent(stack, default));

        OpenMenuOn(PlayerEntityId, stack);

        Assert.IsFalse(Row("Split").Enabled);
    }

    [TestMethod]
    public void ACell_NamesItsOwnStackAsWhatIsDroppedOn()
    {
        var stack = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, 20);
        var cell = CellOf(ShowGrid(PlayerEntityId), stack);

        var target = cell.DropTargetFor(new object(), Point.Zero);

        Assert.AreEqual(new InventoryDropTarget(PlayerEntityId, stack), target);
        Assert.AreSame(target, cell.DropTargetFor(new object(), Point.Zero));
    }
}
