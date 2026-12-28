using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>Selecting several stacks in an item grid, by every gesture, through the real input controller, and the menu for them.</summary>
[TestClass]
[DoNotParallelize]
public sealed class GridSelectionTests
{
    private const int PlayerEntityId = 1;
    private const int ChestEntityId = 2;
    private const int ShopEntityId = 3;
    private static readonly Vector2 ScreenSize = new(1280, 720);

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly ItemCatalog _itemCatalog = new();
    private readonly UiLayerStack _layers = new();
    private readonly PointerState _pointer = new();
    private readonly MapViewState _mapViewState = new();
    private readonly TestPlayerItemDrops _drops = new();
    private readonly TestAmountPrompt _prompt = new();
    private readonly List<uint> _activated = [];
    private readonly World _world = TestWorlds.Create(new Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
    private readonly CursorTextContent _cursorText;
    private readonly ElementPoolService _pool;
    private readonly ContextMenuController _contextMenu;
    private readonly UiInputController _controller;
    private int? _secondaryTargetEntityId;

    public GridSelectionTests()
    {
        var fonts = TestFonts.Shared;
        _pool = TestElementPoolServiceFactory.Create(fonts);
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        _pool.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(_pool, fonts), sprites));
        _pool.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(_pool, fonts), sprites));
        _pool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(_pool, fonts)));
        _cursorText = new CursorTextContent(_pointer, fonts);
        _contextMenu = TestElementPoolServiceFactory.CreateContextMenuController(_pool, _layers);
        _controller = TestUiInputController.Create(_layers, ScreenSize, _components, _world, new EventBus(), _itemCatalog, contextMenuController: _contextMenu, mapViewState: _mapViewState, pointerState: _pointer, amountPrompt: _prompt);
    }

    private ItemSelection Selection => _mapViewState.ItemSelection;

    /// <summary>Adds a stack of an item named name; each has a definition of its own.</summary>
    private uint Add(string name, ushort quantity = 1, bool canTrade = true, int entityId = PlayerEntityId)
    {
        var item = new ItemDefinition(Guid.NewGuid(), name, null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10) { CanTrade = canTrade };
        _itemCatalog.Register(item);
        return InventoryActions.AddItem(_components, entityId, item.Id, quantity);
    }

    /// <summary>Stacks named A, B, C... of one unit each, which the grid shows in that order.</summary>
    private uint[] AddNamed(string names, int entityId = PlayerEntityId) => [.. names.Select(name => Add(name.ToString(), entityId: entityId))];

    private (InventoryGridContent Grid, Window Window) Show(int entityId = PlayerEntityId, float left = 0, float columns = 3)
    {
        var services = TestInventoryServices.Over(_components, _itemCatalog, _world, playerItemDrops: _drops, amountPrompt: _prompt, cursorText: _cursorText);
        var grid = new InventoryGridContent(_world, services, _pool, _contextMenu, entityId, GameplayTag.None, () => _secondaryTargetEntityId, _mapViewState, (_, stackInstanceId) => _activated.Add(stackInstanceId), static _ => { });
        var window = _pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = new Vector2(left, 0),
                Size = new Vector2(columns * (InventoryGridContent.CellSize.X + InventoryGridContent.CellGap) + 4, 400),
                DisplayMode = ElementDisplayMode.Fixed,
            },
        });
        window.SetContent(grid);
        window.Initialize();
        _layers.Add(UiLayer.DynamicHud, window);
        window.Update(new GameTime());
        return (grid, window);
    }

    private static InventoryItemStackCell CellOf(Window window, uint stackInstanceId) =>
        window.ChildElements.OfType<InventoryItemStackCell>().Single(cell => cell.StackInstanceId == stackInstanceId);

    private static MouseState MouseAt(Point point, ButtonState left = ButtonState.Released, ButtonState right = ButtonState.Released) =>
        new(point.X, point.Y, 0, left, ButtonState.Released, right, ButtonState.Released, ButtonState.Released);

    private void ClickAt(Point point, params Keys[] held)
    {
        var keys = new KeyboardState(held);
        _controller.Update(keys, MouseAt(point));
        _controller.Update(keys, MouseAt(point, left: ButtonState.Pressed));
        _controller.Update(keys, MouseAt(point));
    }

    private void Click(Window window, uint stackInstanceId, params Keys[] held) => ClickAt(CellOf(window, stackInstanceId).Rectangle.Center, held);

    private void RightClick(Window window, uint stackInstanceId)
    {
        var point = CellOf(window, stackInstanceId).Rectangle.Center;
        _controller.Update(default, MouseAt(point));
        _controller.Update(default, MouseAt(point, right: ButtonState.Pressed));
        _controller.Update(default, MouseAt(point));
    }

    private void PressControlA(Point pointer)
    {
        _controller.Update(new KeyboardState(Keys.LeftControl), MouseAt(pointer));
        _controller.Update(new KeyboardState(Keys.LeftControl, Keys.A), MouseAt(pointer));
        _controller.Update(default, MouseAt(pointer));
    }

    private Button Row(string label) => _contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == label);

    private string[] MenuLabels() => [.. _contextMenu.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf)];

    private void AssertSelected(int entityId, params uint[] stackInstanceIds)
    {
        Assert.AreEqual(stackInstanceIds.Length, Selection.Count);
        Assert.IsTrue(stackInstanceIds.All(stackInstanceId => Selection.IsSelected(entityId, stackInstanceId)));
    }

    private void OpenShop() => OpenShopAccepting(GameplayTagQuery.Any([GameTags.ItemConsumablePotion]));

    private void OpenShopAccepting(GameplayTagQuery acceptedItems)
    {
        _components.Merge(ShopEntityId, new ShopComponent(acceptedItems: acceptedItems, buyMultiplier: 1f, sellMultiplier: 1f));
        _mapViewState.OpenShopEntityId = ShopEntityId;
    }

    [TestMethod]
    public void ControlAddsAndRemoves_AndAPlainClickSelectsOne()
    {
        var stacks = AddNamed("ABCDE");
        var (_, window) = Show();

        Click(window, stacks[0]);
        Click(window, stacks[2], Keys.LeftControl);
        AssertSelected(PlayerEntityId, stacks[0], stacks[2]);

        Click(window, stacks[0], Keys.LeftControl);
        AssertSelected(PlayerEntityId, stacks[2]);

        Click(window, stacks[4]);
        AssertSelected(PlayerEntityId, stacks[4]);
    }

    [TestMethod]
    public void ShiftSelectsInReadingOrder_AcrossRows()
    {
        var stacks = AddNamed("ABCDEFG");
        var (_, window) = Show(columns: 3);

        Click(window, stacks[1]);
        Click(window, stacks[5], Keys.LeftShift);

        AssertSelected(PlayerEntityId, stacks[1..6]);
    }

    [TestMethod]
    public void ShiftFollowsTheSortTheGridShows()
    {
        var few = Add("A", 1);
        var most = Add("B", 9);
        var some = Add("C", 5);
        var (grid, window) = Show();
        grid.SortOrder = InventorySortOrder.QuantityDescending;
        window.Update(new GameTime());

        Click(window, most);
        Click(window, some, Keys.LeftShift);
        AssertSelected(PlayerEntityId, most, some);
        Assert.IsFalse(Selection.IsSelected(PlayerEntityId, few));
    }

    [TestMethod]
    public void AStackThatCannotLeave_IsSelectedAloneOnly_SaysWhy_AndARangePassesOverIt()
    {
        var first = Add("A");
        var bound = Add("B", canTrade: false);
        var last = Add("C");
        var (_, window) = Show();

        Click(window, first);
        Click(window, bound, Keys.LeftControl);
        AssertSelected(PlayerEntityId, first);
        Assert.AreEqual(InventoryGridContent.CannotLeaveInventoryText, _cursorText.ShownText);

        Click(window, last, Keys.LeftShift);
        AssertSelected(PlayerEntityId, first, last);

        Click(window, bound);
        AssertSelected(PlayerEntityId, bound);
        Click(window, last, Keys.LeftControl);
        AssertSelected(PlayerEntityId, last);
    }

    [TestMethod]
    public void WithAShopOpen_WhatItDoesNotTradeCannotJoin()
    {
        var stacks = AddNamed("AB");
        OpenShopAccepting(GameplayTagQuery.Any([GameTags.ItemConsumableScroll]));
        var (_, window) = Show(columns: 12);

        Click(window, stacks[0]);
        Click(window, stacks[1], Keys.LeftControl);

        AssertSelected(PlayerEntityId, stacks[0]);
        Assert.AreEqual(InventoryGridContent.ShopDoesNotTradeText, _cursorText.ShownText);
    }

    [TestMethod]
    public void OpeningAShop_LetsGoOfWhatItDoesNotTrade()
    {
        var stacks = AddNamed("AB");
        var (_, window) = Show(columns: 12);
        PressControlA(window.Rectangle.Center);
        AssertSelected(PlayerEntityId, stacks);

        OpenShopAccepting(GameplayTagQuery.Any([GameTags.ItemConsumableScroll]));
        window.Update(new GameTime());

        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    public void ClickingInAnotherInventory_StartsANewSelectionThere()
    {
        var own = AddNamed("AB");
        var chest = AddNamed("CD", ChestEntityId);
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);

        Click(window, own[0]);
        Click(window, own[1], Keys.LeftControl);
        Click(chestWindow, chest[0], Keys.LeftControl);

        AssertSelected(ChestEntityId, chest[0]);
    }

    [TestMethod]
    public void ClickingBesideTheCells_SelectsNothing_ButNotWithControlHeld()
    {
        var stacks = AddNamed("AB");
        var (_, window) = Show();
        var empty = new Point(window.Rectangle.Center.X, window.Rectangle.Bottom - 20);
        Click(window, stacks[0]);

        ClickAt(empty, Keys.LeftControl);
        AssertSelected(PlayerEntityId, stacks[0]);

        ClickAt(empty);
        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    public void TwoQuickClicksWithControlHeld_AreNotADoubleClick()
    {
        var stack = Add("A", 5);
        Add("Z", entityId: ChestEntityId);
        _secondaryTargetEntityId = ChestEntityId;
        var (_, window) = Show();

        Click(window, stack, Keys.LeftControl);
        Click(window, stack, Keys.LeftControl);
        Assert.AreEqual(0, Selection.Count);

        Click(window, stack);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stack, out _));

        Click(window, stack);
        Assert.IsFalse(InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stack, out _));
    }

    [TestMethod]
    public void ControlA_SelectsWhatIsListedUnderThePointer_KeepingHiddenOnes_AndPassingOverWhatCannotLeave()
    {
        var stacks = AddNamed("ABC");
        Add("D", canTrade: false);
        var (grid, window) = Show();
        Click(window, stacks[0]);
        grid.NameFilter = "B";
        window.Update(new GameTime());

        PressControlA(window.Rectangle.Center);
        AssertSelected(PlayerEntityId, stacks[0], stacks[1]);
        Assert.AreEqual((2, 1), grid.SeveralSelected);

        grid.NameFilter = string.Empty;
        window.Update(new GameTime());
        PressControlA(window.Rectangle.Center);
        AssertSelected(PlayerEntityId, stacks);
        Assert.AreEqual((3, 0), grid.SeveralSelected);
    }

    [TestMethod]
    public void ShiftClickAfterControlA_SelectsTheRangeFromTheFirstStack()
    {
        var stacks = AddNamed("ABCDE");
        var (_, window) = Show();

        PressControlA(window.Rectangle.Center);
        Click(window, stacks[2], Keys.LeftShift);

        AssertSelected(PlayerEntityId, stacks[..3]);
    }

    [TestMethod]
    public void ControlA_AwayFromAnyGrid_ActsOnTheOneHoldingTheSelection()
    {
        var own = AddNamed("AB");
        AddNamed("CD", ChestEntityId);
        var (_, window) = Show();
        Show(ChestEntityId, left: 500);
        var away = new Point(1200, 700);

        PressControlA(away);
        Assert.AreEqual(0, Selection.Count);

        Click(window, own[0]);
        PressControlA(away);
        AssertSelected(PlayerEntityId, own);
    }

    [TestMethod]
    public void ControlA_WhileTextIsTyped_SelectsNoItems()
    {
        AddNamed("AB");
        var (_, window) = Show();
        var textBox = _pool.CreateElement<TextBox>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(600, 300), Size = new Vector2(100, 24), DisplayMode = ElementDisplayMode.Fixed },
        });
        textBox.Initialize();
        _layers.Add(UiLayer.DynamicHud, textBox);
        ClickAt(textBox.Rectangle.Center);

        PressControlA(window.Rectangle.Center);

        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    public void RightClickingASelectedStack_KeepsTheSelection_AndAnyOtherIsSelectedAlone()
    {
        var stacks = AddNamed("ABC");
        var (_, window) = Show();
        Click(window, stacks[0]);
        Click(window, stacks[1], Keys.LeftControl);

        RightClick(window, stacks[1]);
        AssertSelected(PlayerEntityId, stacks[0], stacks[1]);
        _contextMenu.Close();

        RightClick(window, stacks[2]);
        AssertSelected(PlayerEntityId, stacks[2]);
    }

    [TestMethod]
    public void AStackThatLeaves_IsNoLongerSelected_AndOnePartlyMovedIs()
    {
        var gone = Add("A", 3);
        var partly = Add("B", 3);
        var (_, window) = Show();
        PressControlA(window.Rectangle.Center);
        var stacks = _components.GetMultiPool<InventoryItemStackComponent>();
        var commands = new InventoryCommands(_components, _itemCatalog, _world);

        commands.MoveStacks(PlayerEntityId, ChestEntityId, [gone], TransferAmount.Whole);
        commands.MoveStacks(PlayerEntityId, ChestEntityId, [partly], TransferAmount.Exactly(1));
        window.Update(new GameTime());

        Assert.AreEqual(1, stacks.CountForEntity(PlayerEntityId));
        AssertSelected(PlayerEntityId, partly);
    }

    [TestMethod]
    public void ClosingTheWindow_EndsItsOwnSelection_AndNoOther()
    {
        var own = AddNamed("A");
        AddNamed("B", ChestEntityId);
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        Click(window, own[0]);

        chestWindow.Close();
        AssertSelected(PlayerEntityId, own);

        window.Close();
        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    public void TheMenuForSeveral_GivesThemAll_AndSaysHowManyAreHidden()
    {
        var stacks = AddNamed("ABC");
        _secondaryTargetEntityId = ChestEntityId;
        var (grid, window) = Show();
        PressControlA(window.Rectangle.Center);
        grid.NameFilter = "B";
        window.Update(new GameTime());

        RightClick(window, stacks[1]);
        CollectionAssert.Contains(MenuLabels(), "Give 3 stacks (2 hidden)");
        Row("Give 3 stacks (2 hidden)").HandleClick(Row("Give 3 stacks (2 hidden)").Rectangle.Center);

        Assert.AreEqual(3, _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(ChestEntityId));
        window.Update(new GameTime());
        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    public void TheMenu_MarksEveryStackAsJunk_UntilAllAre_ThenUnmarksThem()
    {
        var stacks = AddNamed("ABC");
        var (_, window) = Show();

        ChooseFromMenuOf(stacks[0], "Mark as junk");
        AssertJunk(stacks[0]);

        PressControlA(window.Rectangle.Center);
        ChooseFromMenuOf(stacks[1], "Mark 3 stacks as junk");
        AssertJunk(stacks);

        PressControlA(window.Rectangle.Center);
        ChooseFromMenuOf(stacks[1], "Unmark 3 stacks as junk");
        AssertJunk();

        void ChooseFromMenuOf(uint stackInstanceId, string label)
        {
            RightClick(window, stackInstanceId);
            Row(label).HandleClick(Row(label).Rectangle.Center);
            _contextMenu.Close();
            window.Update(new GameTime());
        }

        void AssertJunk(params uint[] expected) =>
            CollectionAssert.AreEquivalent(expected, window.ChildElements.OfType<InventoryItemStackCell>().Where(static cell => cell.IsJunk).Select(static cell => cell.StackInstanceId).ToArray());
    }

    [TestMethod]
    public void TheMenu_OffersNoJunkMark_OnAnItemThatCantBeTraded_OrInAnotherInventory()
    {
        var keepsake = Add("A", canTrade: false);
        var chestStack = Add("B", entityId: ChestEntityId);
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);

        RightClick(window, keepsake);
        Assert.IsFalse(MenuLabels().Any(static label => label.Contains("junk")));
        _contextMenu.Close();

        RightClick(chestWindow, chestStack);
        Assert.IsNotEmpty(MenuLabels());
        Assert.IsFalse(MenuLabels().Any(static label => label.Contains("junk")));
    }

    [TestMethod]
    public void TheMenuForSeveral_DisablesWhatTakesOneStack()
    {
        var first = Add("A", 4);
        var second = Add("B", 4);
        var (_, window) = Show();

        RightClick(window, first);
        Assert.IsTrue(Row("Compare").Enabled);
        Assert.IsTrue(Row("Split").Enabled);
        _contextMenu.Close();

        PressControlA(window.Rectangle.Center);
        RightClick(window, second);
        Assert.IsFalse(Row("Compare").Enabled);
        Assert.IsFalse(Row("Split").Enabled);
        Assert.IsTrue(Row("Drop 2 stacks").Enabled);
    }

    /// <summary>Presses stackInstanceId's cell with held down and holds it over onto, still pressed.</summary>
    private void HoldDrag(Window window, uint stackInstanceId, Window onto, params Keys[] held)
    {
        var keys = new KeyboardState(held);
        var start = CellOf(window, stackInstanceId).Rectangle.Center;
        _controller.Update(keys, MouseAt(start));
        _controller.Update(keys, MouseAt(start, left: ButtonState.Pressed));
        _controller.Update(keys, MouseAt(EmptySpaceOf(onto), left: ButtonState.Pressed));
        _controller.Update(keys, MouseAt(EmptySpaceOf(onto), left: ButtonState.Pressed));
    }

    private void Drag(Window window, uint stackInstanceId, Window onto, params Keys[] held)
    {
        HoldDrag(window, stackInstanceId, onto, held);
        _controller.Update(new KeyboardState(held), MouseAt(EmptySpaceOf(onto)));
        window.Update(new GameTime());
    }

    private static Point EmptySpaceOf(Window window) => new(window.Rectangle.Center.X, window.Rectangle.Bottom - 20);

    private int[] QuantitiesHeldBy(int entityId)
    {
        List<InventoryItemStackComponent> stacks = [];
        InventoryQueries.CopyStacksForEntity(_components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        return [.. stacks.Select(stack => (int)stack.Quantity).Order()];
    }

    private void GiveGold(int entityId, int gold) => _components.Merge(entityId, new Game.Modules.Currency.Components.CurrencyComponent(gold, credits: 0));

    [TestMethod]
    public void DraggingASelectedStack_CarriesThemAll_HiddenOnesIncluded()
    {
        var stacks = AddNamed("ABCD");
        var (grid, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        Click(window, stacks[0]);
        Click(window, stacks[2], Keys.LeftShift);
        grid.NameFilter = "B";
        window.Update(new GameTime());

        Drag(window, stacks[1], chestWindow);

        Assert.HasCount(3, QuantitiesHeldBy(ChestEntityId));
        Assert.HasCount(1, QuantitiesHeldBy(PlayerEntityId));
        Assert.AreEqual(0, Selection.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DraggingAnUnselectedStack_SelectsAndMovesItAlone(bool isControlHeld)
    {
        var stacks = AddNamed("ABC");
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        Click(window, stacks[0]);
        Click(window, stacks[1], Keys.LeftControl);
        Keys[] held = isControlHeld ? [Keys.LeftControl] : [];

        HoldDrag(window, stacks[2], chestWindow, held);
        AssertSelected(PlayerEntityId, stacks[2]);

        _controller.Update(new KeyboardState(held), MouseAt(EmptySpaceOf(chestWindow)));
        Assert.HasCount(1, QuantitiesHeldBy(ChestEntityId));
        Assert.HasCount(2, QuantitiesHeldBy(PlayerEntityId));
    }

    [TestMethod]
    public void AControlDragOfSeveral_MovesHalfOfEach_AndLeavesThemSelected()
    {
        var first = Add("A", 5);
        var second = Add("B", 2);
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        PressControlA(window.Rectangle.Center);

        Drag(window, first, chestWindow, Keys.LeftControl);

        CollectionAssert.AreEqual(new[] { 1, 2 }, QuantitiesHeldBy(ChestEntityId));
        AssertSelected(PlayerEntityId, first, second);
    }

    [TestMethod]
    public void AShiftDragOfSeveral_AsksOnce_AndTakesThatFromEach()
    {
        var first = Add("A", 5);
        Add("B", 2);
        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        PressControlA(window.Rectangle.Center);
        _prompt.Answer = 3;

        Drag(window, first, chestWindow, Keys.LeftShift);

        CollectionAssert.AreEqual(new[] { 2, 3 }, QuantitiesHeldBy(ChestEntityId));
        CollectionAssert.AreEqual(new[] { 2 }, QuantitiesHeldBy(PlayerEntityId));
        Assert.AreEqual(5, _prompt.Requests.Single().Maximum);
    }

    [TestMethod]
    public void DraggingFourIntoAChestWithRoomForTwo_MovesTwo_AndLeavesTwoSelected()
    {
        var stacks = AddNamed("ABCD");
        for (var filled = 0; filled < InventoryCapacity.MaxNonPlayerStackCount - 2; filled++)
        {
            InventoryActions.AddItem(_components, ChestEntityId, Guid.NewGuid(), quantity: 1);
        }

        var (_, window) = Show();
        var (_, chestWindow) = Show(ChestEntityId, left: 500);
        PressControlA(window.Rectangle.Center);

        Drag(window, stacks[3], chestWindow);

        AssertSelected(PlayerEntityId, stacks[2], stacks[3]);
        HoldDrag(window, stacks[3], chestWindow);
        Assert.AreEqual(MouseCursor.No, _controller.CurrentCursor, "Now full.");
    }

    [TestMethod]
    public void OverAShopThatCannotAffordThem_TheCursorRefuses_UntilItCan()
    {
        var stacks = AddNamed("AB");
        GiveGold(PlayerEntityId, 0);
        GiveGold(ShopEntityId, 1);
        OpenShop();
        var (_, window) = Show(columns: 12);
        var (_, shopWindow) = Show(ShopEntityId, left: 700, columns: 12);
        PressControlA(window.Rectangle.Center);

        Drag(window, stacks[0], shopWindow);
        Assert.HasCount(2, QuantitiesHeldBy(PlayerEntityId));

        HoldDrag(window, stacks[0], shopWindow);
        Assert.AreEqual(MouseCursor.No, _controller.CurrentCursor);

        _components.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().Remove(ShopEntityId);
        GiveGold(ShopEntityId, 1000);
        _controller.Update(default, MouseAt(EmptySpaceOf(shopWindow), left: ButtonState.Pressed));
        Assert.AreNotEqual(MouseCursor.No, _controller.CurrentCursor);

        _controller.Update(default, MouseAt(EmptySpaceOf(shopWindow)));
        Assert.HasCount(2, QuantitiesHeldBy(ShopEntityId));
    }

    [TestMethod]
    public void SellingSeveral_IsOneDealAtTheirPriceTogether()
    {
        AddNamed("AB");
        _components.Merge(PlayerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        _components.Merge(ShopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        OpenShop();
        _secondaryTargetEntityId = ShopEntityId;
        var (_, window) = Show(columns: 12);
        PressControlA(window.Rectangle.Center);

        RightClick(window, window.ChildElements.OfType<InventoryItemStackCell>().First().StackInstanceId);
        var row = _contextMenu.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button).StartsWith("Sell 2 stacks - "));
        var price = int.Parse(MenuRows.LabelOf(row)["Sell 2 stacks - ".Length..^1]);
        row.HandleClick(row.Rectangle.Center);

        Assert.IsGreaterThan(0, price);
        Assert.AreEqual(price, _components.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(PlayerEntityId).Gold);
        Assert.AreEqual(2, _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(ShopEntityId));
    }
}
