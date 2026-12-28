using Engine.ECS.Components;
using Engine.Math;
using Engine.Tiles;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// Shop-mode coverage for InventoryGridContent -- toggling MapViewState.OpenShopEntityId switches
/// between plain InventoryItemStackCell and the wider, price-showing ShopItemStackCell (see
/// InventoryGridContent.ActiveCellSize/RebuildCells), and drives per-cell DealableQuantity off shop
/// trade eligibility (tag match + the paying side's own Gold, see UpdateShopDeals) --
/// independent of, and computed alongside, CompareState's own Item Details Comparison eligibility.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class InventoryGridContentShopModeTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;

    private static readonly Guid PotionItemId = Guid.NewGuid();
    private static readonly Guid ToolItemId = Guid.NewGuid();
    private const int PotionValue = 10;
    private const int ToolValue = 20;

    private static readonly PotionActivator TestPotionActivator = new(new TargetingSpec(TargetShape.Self, MaximumRange: 0, AreaSize: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, 60, null));

    private static (InventoryGridContent Grid, Window HostWindow, ComponentManager ComponentManager, MapViewState MapViewState) Build(int gridEntityId)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState();

        var itemCatalog = new ItemCatalog();
        // Activator: TestPotionActivator -- lets tests arm Item Details Comparison against this item
        // (MapViewState.CompareRequiredActivatorType) alongside shop mode, see the coexistence test below.
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], Activator: TestPotionActivator, GoldValue: PotionValue));
        itemCatalog.Register(new ItemDefinition(ToolItemId, "Test Tool", null, "t", Color.White, Tags: [], Effects: [], GoldValue: ToolValue));

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var grid = new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, gridEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { });

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();
        grid.Initialize(hostWindow);

        return (grid, hostWindow, componentManager, mapViewState);
    }

    [TestMethod]
    public void OutsideShopMode_BuildsPlainInventoryItemStackCells()
    {
        var (grid, hostWindow, componentManager, _) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        grid.Update(new GameTime());

        Assert.IsTrue(hostWindow.ChildElements.OfType<InventoryItemStackCell>().Any());
        Assert.IsFalse(hostWindow.ChildElements.OfType<ShopItemStackCell>().Any());
    }

    [TestMethod]
    public void OpeningShop_SwitchesGridToShopItemStackCells()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 3);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var shopCell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        // ShopItemStackCell IS an InventoryItemStackCell (subclass) -- every cell OfType<InventoryItemStackCell>() finds here must be the shop-mode subtype, not the plain base one.
        Assert.AreEqual(hostWindow.ChildElements.OfType<InventoryItemStackCell>().Count(), hostWindow.ChildElements.OfType<ShopItemStackCell>().Count());
        Assert.AreEqual(InventoryGridContent.CardWidth, shopCell.CurrentSize.X);
        Assert.AreEqual(InventoryGridContent.CellSize.Y, shopCell.CurrentSize.Y);
    }

    [TestMethod]
    public void BuyingItemAlreadyOwned_ShowsOneSellableCellHoldingBoth()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 5);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var shopStackInstanceId = InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 2);
        InventoryActions.MoveUnits(componentManager, new ItemCatalog(), ShopEntityId, PlayerEntityId, shopStackInstanceId, TransferAmount.Whole, playerQuery: TestPlayerQuery.NoPlayer);
        grid.Update(new GameTime());

        var playerCell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, playerCell.StackInstanceId, out var heldStack));
        Assert.AreEqual((ushort)7, heldStack.Quantity);
        Assert.IsNull(playerCell.DealableQuantity);
    }

    [TestMethod]
    public void ClosingShop_RevertsGridToPlainCells()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());
        Assert.IsTrue(hostWindow.ChildElements.OfType<ShopItemStackCell>().Any());

        mapViewState.OpenShopEntityId = null;
        grid.Update(new GameTime());

        Assert.IsFalse(hostWindow.ChildElements.OfType<ShopItemStackCell>().Any());
        Assert.IsTrue(hostWindow.ChildElements.OfType<InventoryItemStackCell>().Any());
    }

    [TestMethod]
    public void PlayerGrid_ShopCannotAffordWrongTagItem_MarksCellIneligible()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, ToolItemId, quantity: 1);
        // Potion-only shop -- a Tool-tagged item can never be sold to it, regardless of Gold.
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(0, cell.DealableQuantity);
    }

    [TestMethod]
    public void PlayerGrid_ShopCanAffordMatchingTagItem_MarksCellEligible()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 2);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.IsNull(cell.DealableQuantity);
    }

    /// <summary>
    /// Regression coverage for the "Fix Compare in shop mode" fix -- CompareState (Item Details
    /// Comparison) and DealableQuantity (shop trade eligibility) must be computed independently on
    /// the same cell, neither one overwriting the other, so arming Compare while a shop is open (or
    /// vice versa) renders both cues correctly instead of one silently winning.
    /// </summary>
    [TestMethod]
    public void ComparisonAndShopEligibility_BothArmedTogether_AreComputedIndependently()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1); // shop-eligible (Potion tag, shop can afford), comparison-eligible (Activator matches).
        InventoryActions.AddItem(componentManager, PlayerEntityId, ToolItemId, quantity: 1); // shop-ineligible (wrong tag), comparison-ineligible (no Activator).
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.CompareRequiredActivatorType = typeof(PotionActivator);
        grid.Update(new GameTime());

        var cells = hostWindow.ChildElements.OfType<ShopItemStackCell>().ToList();
        var potionCell = cells.Single(c => c.ItemDefinitionId == PotionItemId);
        var toolCell = cells.Single(c => c.ItemDefinitionId == ToolItemId);

        Assert.IsNull(potionCell.DealableQuantity, "Potion is tag-matched and affordable -- shop eligibility must still work with Compare armed.");
        Assert.AreEqual(CellCompareState.Eligible, potionCell.CompareState, "Potion's Activator matches the armed comparison type.");

        Assert.AreEqual(0, toolCell.DealableQuantity, "Tool doesn't match the shop's AcceptedItems.");
        Assert.AreEqual(CellCompareState.Ineligible, toolCell.CompareState, "Tool has no Activator at all, so it can never match the armed comparison type.");
    }

    [TestMethod]
    public void ShopGrid_PlayerCannotAfford_MarksCellIneligible()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 5); // 5 * ceil(10*1.10)=11 => 55G, player can't afford
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 5, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(0, cell.DealableQuantity);
    }

    /// <summary>
    /// Regression test for a confirmed live bug: a just-purchased item landing in the player's own
    /// grid (a version-triggered RebuildCells, not the shop-mode-toggle one) rendered as disabled/
    /// greyed until some unrelated later Update happened to work its state out again --
    /// RebuildCells itself never used to leave freshly-built cells with correct eligibility, only
    /// Update's own trailing call did, and Initialize (the very first RebuildCells, with no
    /// trailing call of its own) never got that follow-up at all. Builds the grid
    /// with shop mode ALREADY active and the item ALREADY in place before Initialize ever runs --
    /// mirrors a shop window that opens showing stock it can already afford -- and asserts
    /// eligibility is correct immediately, with no Update call at all.
    /// </summary>
    [TestMethod]
    public void Initialize_ShopModeAlreadyActiveWithAffordableItem_CellIsEligibleWithNoUpdateCall()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());

        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: PotionValue));

        // Everything set up BEFORE Initialize -- item already in the player's inventory, shop
        // already able to afford it, and OpenShopEntityId already pointing at it -- the exact
        // "shop window opens showing stock the player can already afford" shape, not a rebuild
        // triggered later by an Update call.
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        var mapViewState = new MapViewState { OpenShopEntityId = ShopEntityId };

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var grid = new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, PlayerEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { });

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();

        grid.Initialize(hostWindow); // No grid.Update(...) call anywhere in this test.

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.IsNull(cell.DealableQuantity);
    }

    [TestMethod]
    public void ShopGrid_PlayerCanAfford_MarksCellEligibleAndSetsPriceText()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.IsNull(cell.DealableQuantity);
    }

    [TestMethod]
    public void ShopGrid_StockBelowDefaultPreferredLevel_CellReadsUnderstocked()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        // No ShopStockPreferenceComponent recorded -- falls back to ShopStockPricing.DefaultPreferredStockLevel
        // (20), whose 5-band edges are (10, 15, 25, 30); 12 sits in the Understocked band [10, 14].
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 12);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Understocked, cell.StockStatus);
        // Understocked on the shop's own grid is a worse price to buy at -- unfavorable, not favorable.
        Assert.IsTrue(cell.IsThisGridTheShop);
        Assert.IsTrue(cell.PriceIsUnfavorable);
        Assert.IsFalse(cell.PriceIsFavorable);
    }

    [TestMethod]
    public void ShopGrid_StockFarBelowDefaultPreferredLevel_CellReadsDesperate()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        // Default preferred level 20 -> edges (10, 15, 25, 30); 1 sits below the Desperate edge (10).
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Desperate, cell.StockStatus);
        Assert.IsTrue(cell.PriceIsUnfavorable);
        Assert.IsFalse(cell.PriceIsFavorable);
    }

    [TestMethod]
    public void ShopGrid_StockAboveDefaultOverstockThreshold_CellReadsOverstocked()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        // Default preferred level 20 -> edges (10, 15, 25, 30); 30 sits at the Overstocked band's own upper edge.
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 30);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Overstocked, cell.StockStatus);
        // Overstocked on the shop's own grid is a better price to buy at -- favorable, not unfavorable.
        Assert.IsTrue(cell.PriceIsFavorable);
        Assert.IsFalse(cell.PriceIsUnfavorable);
    }

    [TestMethod]
    public void ShopGrid_StockFarAboveDefaultOverstockThreshold_CellReadsFlooded()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        // Default preferred level 20 -> edges (10, 15, 25, 30); 999 sits well past the Flooded edge (30).
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 999);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 10000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Flooded, cell.StockStatus);
        Assert.IsTrue(cell.PriceIsFavorable);
        Assert.IsFalse(cell.PriceIsUnfavorable);
    }

    [TestMethod]
    public void ShopGrid_StockWithinPreferredBand_CellReadsNormal()
    {
        var (grid, hostWindow, componentManager, mapViewState) = Build(ShopEntityId);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.GetMultiPool<ShopStockPreferenceComponent>().Add(ShopEntityId, new ShopStockPreferenceComponent(PotionItemId, preferredStockLevel: 1));
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Normal, cell.StockStatus);
        Assert.IsFalse(cell.PriceIsFavorable);
        Assert.IsFalse(cell.PriceIsUnfavorable);
    }

    [TestMethod]
    public void PlayerGrid_ShopUnderstocked_CellReadsUnderstockedAndFavorable()
    {
        // StockStatus is always keyed off the shop's own stock, not whichever grid is rendering --
        // the player's own grid while shop mode is active must read the shop's Understocked status
        // too (see InventoryGridContent.ComputeShopStockStatus's own doc comment). Unlike the shop's
        // own grid, Understocked on the PLAYER's grid is a *better* price to sell at -- favorable.
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 12); // shop itself is understocked (default preferred 20 -> edges 10/15/25/30)
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Understocked, cell.StockStatus);
        Assert.IsFalse(cell.IsThisGridTheShop);
        Assert.IsTrue(cell.PriceIsFavorable);
        Assert.IsFalse(cell.PriceIsUnfavorable);
    }

    [TestMethod]
    public void PlayerGrid_ShopOverstocked_CellReadsOverstockedAndUnfavorable()
    {
        // The mirror image of PlayerGrid_ShopUnderstocked_CellReadsUnderstockedAndFavorable --
        // Overstocked is a *worse* price to sell at on the player's own grid, the opposite of what
        // it means on the shop's own grid.
        var (grid, hostWindow, componentManager, mapViewState) = Build(PlayerEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 30); // shop itself is overstocked
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        Assert.AreEqual(StockStatus.Overstocked, cell.StockStatus);
        Assert.IsFalse(cell.PriceIsFavorable);
        Assert.IsTrue(cell.PriceIsUnfavorable);
    }

    /// <summary>
    /// Same shape as Build, but parameterized on getSecondaryTargetEntityId/tradeGridIsShopSide and
    /// returning the ContextMenuController/World too -- what BuildItemContextMenu's own "Sell"/
    /// "Buy"/"Add to trade" and the trade-grid right-click-removes-immediately tests below all
    /// need, none of which Build's own callers (secondary target always null, never a trade column)
    /// exercise.
    /// </summary>
    private static (InventoryGridContent Grid, Window HostWindow, ComponentManager ComponentManager, MapViewState MapViewState, ContextMenuController ContextMenuController, Game.World.World World) BuildForContextMenu(
        int gridEntityId, Func<int?> getSecondaryTargetEntityId, bool? tradeGridIsShopSide = null, TestPlayerItemDrops? playerItemDrops = null)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<TradeItemStackCell>(() => new TradeItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<EmptyTradeSlotCell>(() => new EmptyTradeSlotCell(TestElementServices.For(windowService, fontService)));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var layers = new UiLayerStack();
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, layers);
        var mapViewState = new MapViewState();

        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: PotionValue));
        itemCatalog.Register(new ItemDefinition(ToolItemId, "Test Tool", null, "t", Color.White, Tags: [], Effects: [], GoldValue: ToolValue));

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var grid = new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world, playerItemDrops: playerItemDrops), windowService, contextMenuController, gridEntityId, filterTag: Engine.Tags.GameplayTag.None, getSecondaryTargetEntityId, mapViewState, static (_, _) => { }, static _ => { }, tradeGridIsShopSide);

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();
        grid.Initialize(hostWindow);

        return (grid, hostWindow, componentManager, mapViewState, contextMenuController, world);
    }

    private static string[] MenuLabels(ContextMenuController contextMenuController) =>
        contextMenuController.Menu.ChildElements.OfType<Button>().Select(b => MenuRows.LabelOf(b)).ToArray();

    [TestMethod]
    public void RightClick_PlayerCellWithShopSecondaryTarget_ShowsSellNotGive()
    {
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(PlayerEntityId, () => ShopEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Sell");
        CollectionAssert.DoesNotContain(MenuLabels(contextMenuController), "Give");
    }

    [TestMethod]
    public void RightClick_ShopCellWithShopSecondaryTarget_ShowsBuyNotTake()
    {
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(ShopEntityId, () => ShopEntityId);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Buy");
        CollectionAssert.DoesNotContain(MenuLabels(contextMenuController), "Take");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RightClick_PlayerCellWithAShopOpen_OffersDrop_EnabledOnlyWhereADropWouldBeTaken(bool acceptsDrops)
    {
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(PlayerEntityId, () => ShopEntityId, playerItemDrops: new TestPlayerItemDrops { AcceptsDrops = acceptsDrops });
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single().OnRightClicked!.Invoke(Point.Zero);

        Assert.AreEqual(acceptsDrops, contextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Drop").Enabled);
    }

    [TestMethod]
    public void RightClick_PlayerCellWithNonShopSecondaryTarget_KeepsGiveLabel()
    {
        const int corpseEntityId = 99;
        var (grid, hostWindow, componentManager, _, contextMenuController, _) = BuildForContextMenu(PlayerEntityId, () => corpseEntityId);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Give");
        CollectionAssert.DoesNotContain(MenuLabels(contextMenuController), "Sell");
    }

    [TestMethod]
    public void RightClick_PlayerCellWhileShopOpen_OffersAddToTradeAndMovesStackThere()
    {
        const int tradePlayerEntityId = 50;
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(PlayerEntityId, () => null);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(tradePlayerEntityId, -1);
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Add to trade");

        var addToTradeButton = contextMenuController.Menu.ChildElements.OfType<Button>().Single(b => MenuRows.LabelOf(b) == "Add to trade");
        addToTradeButton.HandleClick(addToTradeButton.Rectangle.Center);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, PlayerEntityId, PotionItemId, out _));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, tradePlayerEntityId, PotionItemId, out _));
    }

    /// <summary>
    /// "Add to trade" was never explicitly
    /// capped, relying entirely on InventoryActions.MoveUnits' own
    /// InventoryCapacity.HasRoomForNewStack check (the same 20-stack, non-player cap every other
    /// transfer destination already respects) -- this confirms that generic check actually holds
    /// for a trade-offer entity specifically, refusing a 21st stack rather than silently exceeding
    /// the grid's own fixed 20-slot layout (InventoryCapacity.MaxNonPlayerStackCount).
    /// </summary>
    [TestMethod]
    public void RightClick_AddToTrade_RefusesA21stStackOnceTradeColumnIsFull()
    {
        const int tradePlayerEntityId = 50;
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(PlayerEntityId, () => null);
        InventoryActions.AddItem(componentManager, PlayerEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(tradePlayerEntityId, -1);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            stacks.Add(tradePlayerEntityId, new InventoryItemStackComponent(Guid.NewGuid(), quantity: 1));
        }

        grid.Update(new GameTime());
        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        var addToTradeButton = contextMenuController.Menu.ChildElements.OfType<Button>().Single(b => MenuRows.LabelOf(b) == "Add to trade");
        addToTradeButton.HandleClick(addToTradeButton.Rectangle.Center);

        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, PlayerEntityId, PotionItemId, out _), "The item must still be in the player's own inventory -- the transfer must have been refused.");
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount, stacks.CountForEntity(tradePlayerEntityId), "The trade column must still hold exactly its pre-seeded 20 stacks, not 21.");
    }

    [TestMethod]
    public void RightClick_ShopCellWhileShopOpen_OffersAddToTradeAndMovesStackThere()
    {
        const int tradeShopEntityId = 51;
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(ShopEntityId, () => null);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(-1, tradeShopEntityId);
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Add to trade");

        var addToTradeButton = contextMenuController.Menu.ChildElements.OfType<Button>().Single(b => MenuRows.LabelOf(b) == "Add to trade");
        addToTradeButton.HandleClick(addToTradeButton.Rectangle.Center);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, ShopEntityId, PotionItemId, out _));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, tradeShopEntityId, PotionItemId, out _));
    }

    /// <summary>
    /// An unaffordable-but-right-tag item (0 Gold, Potion vs. a Potion-only shop) must still offer
    /// "Add to trade" (CanStageInTrade, tag match only -- see its own doc comment) but must NOT
    /// "Add to trade" (CanStageInTrade, tag match only -- see its own doc comment) but shows "Buy"
    /// disabled: the deal rule refuses it (the player hasn't the Gold), so it can be staged for a
    /// trade/barter, just not bought outright.
    /// </summary>
    [TestMethod]
    public void RightClick_UnaffordableShopCell_OffersAddToTrade_AndBuyDisabled()
    {
        const int tradeShopEntityId = 51;
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(ShopEntityId, () => ShopEntityId);
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 1);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 0, credits: 0));
        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(-1, tradeShopEntityId);
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        Assert.AreEqual(0, cell.DealableQuantity, "Sanity check: 0 Gold can't afford this item.");
        Assert.IsTrue(cell.CanStageInTrade, "Sanity check: the item's own tag still matches the shop.");

        cell.OnRightClicked!.Invoke(Point.Zero);

        Assert.IsTrue(contextMenuController.IsOpen);
        CollectionAssert.Contains(MenuLabels(contextMenuController), "Add to trade");
        Assert.IsFalse(contextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Buy").Enabled);
    }

    [TestMethod]
    public void RightClick_TradePlayerColumnCell_OffersRemoveFromTrade_WhichReturnsTheStack()
    {
        const int tradePlayerEntityId = 50;
        var (grid, hostWindow, componentManager, _, contextMenuController, _) = BuildForContextMenu(tradePlayerEntityId, () => null, tradeGridIsShopSide: false);
        InventoryActions.AddItem(componentManager, tradePlayerEntityId, PotionItemId, quantity: 1);
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        cell.OnRightClicked!.Invoke(Point.Zero);

        CollectionAssert.AreEqual(new[] { "Remove from trade" }, MenuLabels(contextMenuController));
        var remove = contextMenuController.Menu.ChildElements.OfType<Button>().Single();
        remove.HandleClick(remove.Rectangle.Center);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradePlayerEntityId, PotionItemId, out _));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, PlayerEntityId, PotionItemId, out _));
    }

    [TestMethod]
    public void DoubleClick_TradeShopColumnCell_ReturnsTheStackToTheShop()
    {
        const int tradeShopEntityId = 51;
        var (grid, hostWindow, componentManager, mapViewState, _, _) = BuildForContextMenu(tradeShopEntityId, () => null, tradeGridIsShopSide: true);
        InventoryActions.AddItem(componentManager, tradeShopEntityId, PotionItemId, quantity: 1);
        mapViewState.OpenShopEntityId = ShopEntityId;
        grid.Update(new GameTime());

        var cell = hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        Assert.IsTrue(cell.HandleDoubleClick(cell.Rectangle.Center));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradeShopEntityId, PotionItemId, out _));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, ShopEntityId, PotionItemId, out _));
    }

    [TestMethod]
    public void TradeGrid_Empty_FillsAllSlotsWithEmptySlotCells()
    {
        const int tradePlayerEntityId = 50;
        var (grid, hostWindow, _, _, _, _) = BuildForContextMenu(tradePlayerEntityId, () => null, tradeGridIsShopSide: false);

        grid.Update(new GameTime());

        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount, hostWindow.ChildElements.OfType<EmptyTradeSlotCell>().Count());
        Assert.IsFalse(hostWindow.ChildElements.OfType<InventoryItemStackCell>().Any(), "An empty grid has no real cells at all -- InventoryItemStackCell also matches TradeItemStackCell (its subclass), so this alone rules out both.");
    }

    /// <summary>Confirms the fill count tracks *displayed* cells, not raw physical stacks -- two distinct items here produce exactly two real cells (no merging, since they're different ItemDefinitionIds), so the count formula (capacity minus displayed cells) generalizes beyond the all-empty case above.</summary>
    [TestMethod]
    public void TradeGrid_SomeStacks_FillsOnlyTheRemainderWithEmptySlotCells()
    {
        const int tradeShopEntityId = 51;
        var (grid, hostWindow, componentManager, mapViewState, _, _) = BuildForContextMenu(tradeShopEntityId, () => null, tradeGridIsShopSide: true);
        mapViewState.OpenShopEntityId = ShopEntityId;
        InventoryActions.AddItem(componentManager, tradeShopEntityId, PotionItemId, quantity: 1);
        InventoryActions.AddItem(componentManager, tradeShopEntityId, ToolItemId, quantity: 1);

        grid.Update(new GameTime());

        Assert.AreEqual(2, hostWindow.ChildElements.OfType<InventoryItemStackCell>().Count(), "Sanity check: two distinct items, no merging.");
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount - 2, hostWindow.ChildElements.OfType<EmptyTradeSlotCell>().Count());
        Assert.AreEqual(2, grid.VisibleItemCount, "Decoration cells must never count as real, visible items.");
    }

    /// <summary>Only the trade window's own two columns get this treatment -- an ordinary shop-mode grid (the real shop's own, or the player's own while shop mode is active) never fills its unused space with decoration, empty or not.</summary>
    [TestMethod]
    public void NonTradeGrid_Empty_NeverGetsEmptySlotCells()
    {
        var (grid, hostWindow, _, mapViewState) = Build(PlayerEntityId);
        mapViewState.OpenShopEntityId = ShopEntityId;

        grid.Update(new GameTime());

        Assert.IsFalse(hostWindow.ChildElements.OfType<EmptyTradeSlotCell>().Any());
    }

    /// <summary>
    /// Regression test for a confirmed bug fixed this session: with part of an item's stock staged
    /// in the trade window's own shop-side column (MapViewState.ReservedEntityIds.TradeOfferShopEntityId), the price
    /// this grid shows for the *remaining* physical stack on the real shop's own grid used to be
    /// computed against the trade-inclusive "effective" stock (more stock -> a cheaper buy band for
    /// the same quantity), while ShopActions.TryBuyFromShop -- what actually charges Gold for a
    /// direct purchase -- only ever reads the shop's plain physical stock. See
    /// InventoryGridContent.EffectiveStockForThisGrid's own doc comment for why the real shop's own
    /// grid must price off the same number TryBuyFromShop does. Sets up its own World/ItemCatalog
    /// (Build's own helper doesn't expose either) the same way Initialize_ShopModeAlreadyActiveWith
    /// AffordableItem_CellIsEligibleWithNoUpdateCall above already does.
    /// </summary>
    [TestMethod]
    public void ShopGridPrice_MatchesActualChargeFromTryBuyFromShop_EvenWithStockStagedInTradeWindow()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState();

        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: PotionValue));

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var grid = new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, ShopEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { });

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();
        grid.Initialize(hostWindow);

        const int tradeShopEntityId = 99;
        InventoryActions.AddItem(componentManager, ShopEntityId, PotionItemId, quantity: 5); // still physically on the shop
        InventoryActions.AddItem(componentManager, tradeShopEntityId, PotionItemId, quantity: 5); // staged in the trade window's shop-side column

        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 0, credits: 0));
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        mapViewState.OpenShopEntityId = ShopEntityId;
        mapViewState.ReservedEntityIds = new ReservedEntityIds(-1, tradeShopEntityId);
        grid.Update(new GameTime());

        var shopCell = hostWindow.ChildElements.OfType<ShopItemStackCell>().Single();
        var displayedPrice = shopCell.TotalPrice;
        var stackInstanceId = shopCell.StackInstanceId;

        var goldBefore = componentManager.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerEntityId).Gold;
        Assert.IsTrue(ShopActions.TryBuyFromShop(componentManager, itemCatalog, PlayerEntityId, ShopEntityId, stackInstanceId, world));
        var goldAfter = componentManager.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerEntityId).Gold;

        Assert.AreEqual(displayedPrice, goldBefore - goldAfter, "The price the real shop grid displayed must equal what TryBuyFromShop actually charged -- staged trade stock must not change the real grid's own price.");
    }

    private const int TradePlayerEntityId = 50;
    private const int TradeShopEntityId = 51;
    private const int CorpseEntityId = 99;

    [TestMethod]
    [DataRow("Give", PlayerEntityId, CorpseEntityId, null)]
    [DataRow("Take", CorpseEntityId, PlayerEntityId, null)]
    [DataRow("Sell", PlayerEntityId, ShopEntityId, null)]
    [DataRow("Buy", ShopEntityId, PlayerEntityId, null)]
    [DataRow("Add to trade", PlayerEntityId, TradePlayerEntityId, null)]
    [DataRow("Add to trade", ShopEntityId, TradeShopEntityId, null)]
    [DataRow("Remove from trade", TradePlayerEntityId, PlayerEntityId, false)]
    [DataRow("Remove from trade", TradeShopEntityId, ShopEntityId, true)]
    public void EveryWindowsMenu_MovesHalfAStackFromItsVerbsSubmenu(string verb, int gridEntityId, int destinationEntityId, bool? tradeGridIsShopSide)
    {
        var isLooting = verb is "Give" or "Take";
        var (grid, hostWindow, componentManager, mapViewState, contextMenuController, _) = BuildForContextMenu(gridEntityId, () => isLooting ? CorpseEntityId : ShopEntityId, tradeGridIsShopSide);
        InventoryActions.AddItem(componentManager, gridEntityId, PotionItemId, quantity: 20);
        componentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 10000, credits: 0));
        if (!isLooting)
        {
            componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
            componentManager.Merge(ShopEntityId, new CurrencyComponent(gold: 10000, credits: 0));
            mapViewState.OpenShopEntityId = ShopEntityId;
            mapViewState.ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId);
        }

        grid.Update(new GameTime());
        hostWindow.ChildElements.OfType<InventoryItemStackCell>().Single().OnRightClicked!.Invoke(Point.Zero);

        var labels = MenuLabels(contextMenuController);
        CollectionAssert.Contains(labels, verb);
        Click(contextMenuController.Dropdowns.Menu, label => label == verb);
        Click(contextMenuController.Dropdowns.OpenMenus[1], static label => label.StartsWith("Half (10)", StringComparison.Ordinal));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, gridEntityId, PotionItemId, out var left));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, destinationEntityId, PotionItemId, out var moved));
        Assert.AreEqual(((ushort)10, (ushort)10), (left.Quantity, moved.Quantity));

        static void Click(Element menu, Func<string, bool> isWanted)
        {
            var row = menu.ChildElements.OfType<Button>().Single(button => isWanted(MenuRows.LabelOf(button)));
            row.HandleClick(row.Rectangle.Center);
        }
    }
}
