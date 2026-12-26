using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Floors;
using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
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

namespace Tests.Presentation;

/// <summary>What a grid cell shows of the shop deal rule: how much of its stack can be dealt and for how much, always the menu's own answer, brought up to date when anything it depends on changes.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ShopCellDealTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;
    private const int PlayerOfferEntityId = 3;
    private const int ShopOfferEntityId = 4;
    private const int ItemCap = 30;

    private static readonly Guid PotionItemId = Guid.NewGuid();

    private sealed record Fixture(ComponentManager Components, World World, MapViewState MapViewState, InventoryServices Services, ElementPoolService Pool)
    {
        public StackMoves Moves { get; } = new(Services.ItemCatalog, Services.InventoryView, Services.InventoryCommands, Services.ShopCommands);

        public GridOf Grid(int entityId, bool? isTradeShopSide = null)
        {
            var hostWindow = Pool.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
            });
            hostWindow.ContentPadding = Vector2.Zero;
            hostWindow.Initialize();
            var content = new InventoryGridContent(World, Services, Pool, TestElementPoolServiceFactory.CreateContextMenuController(Pool, new UiLayerStack()), entityId, Engine.Tags.GameplayTag.None, static () => null, MapViewState, static (_, _) => { }, static _ => { }, isTradeShopSide);
            content.Initialize(hostWindow);
            return new GridOf(content, hostWindow);
        }

        public void SetGold(int entityId, int gold)
        {
            using var write = Components.GetPackedPool<CurrencyComponent>().Write(entityId);
            write.Value.Gold = gold;
        }
    }

    private sealed record GridOf(InventoryGridContent Content, Window Window)
    {
        public ShopItemStackCell Cell => Window.ChildElements.OfType<ShopItemStackCell>().Single();

        public ShopItemStackCell UpdatedCell()
        {
            Content.Update(new GameTime());
            return Cell;
        }
    }

    private static Fixture Build(int playerGold = 1000, int shopGold = 1000)
    {
        var components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        pool.RegisterFactory(() => new InventoryItemStackCell(TestElementServices.For(pool, TestFonts.Shared), sprites));
        pool.RegisterFactory(() => new ShopItemStackCell(TestElementServices.For(pool, TestFonts.Shared), sprites));
        pool.RegisterFactory(() => new TradeItemStackCell(TestElementServices.For(pool, TestFonts.Shared), sprites));
        pool.RegisterFactory(() => new EmptyTradeSlotCell(TestElementServices.For(pool, TestFonts.Shared)));

        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10, MaximumShopStock: ItemCap));
        var world = TestWorlds.Create(new Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);

        components.Merge(ShopEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.5f, sellMultiplier: 0.5f));
        components.Merge(ShopEntityId, new UnlimitedStackCountComponent());
        components.Merge(ShopEntityId, new CurrencyComponent(gold: shopGold, credits: 0));
        components.Merge(PlayerEntityId, new CurrencyComponent(gold: playerGold, credits: 0));
        var mapViewState = new MapViewState { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(PlayerOfferEntityId, ShopOfferEntityId) };
        var services = TestInventoryServices.Over(components, itemCatalog, world);
        return new Fixture(components, world, mapViewState, services with { ShopCommands = services.ShopCommands.WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId) }, pool);
    }

    private static uint Give(Fixture fixture, int entityId, int quantity) =>
        InventoryActions.AddItem(fixture.Components, entityId, PotionItemId, (ushort)quantity);

    [TestMethod]
    public void ACell_ShowsWhatTheMenuAllows_AtEveryGoldStockAndQuantity()
    {
        foreach (var isPurchase in new[] { true, false })
        {
            foreach (var stock in new[] { 1, 12, 25, ItemCap - 1, ItemCap, ItemCap + 5 })
            {
                foreach (var quantity in new[] { 1, 2, 7, 20 })
                {
                    foreach (var gold in new[] { 0, 4, 5, 20, 60, 150, 400, 5000 })
                    {
                        var fixture = Build(isPurchase ? gold : 0, isPurchase ? 0 : gold);
                        var dealt = isPurchase ? stock : quantity;
                        var shopStack = Give(fixture, ShopEntityId, stock);
                        var stackInstanceId = isPurchase ? shopStack : Give(fixture, PlayerEntityId, quantity);
                        var cell = fixture.Grid(isPurchase ? ShopEntityId : PlayerEntityId).Cell;

                        var move = isPurchase
                            ? fixture.Moves.Purchase(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId])
                            : fixture.Moves.Sale(PlayerEntityId, ShopEntityId, PlayerEntityId, [stackInstanceId]);
                        var situation = $"{(isPurchase ? "buying" : "selling")} {dealt}, stock {stock}, gold {gold}";

                        foreach (var amount in new[] { TransferAmount.Whole, TransferAmount.Half, TransferAmount.Exactly(1) })
                        {
                            Assert.AreEqual(
                                fixture.Services.ShopCommands.EvaluateDeal(isPurchase
                                    ? ShopDeals.Purchase(fixture.Components, fixture.Services.ItemCatalog, PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId], amount, fixture.World)
                                    : ShopDeals.Sale(fixture.Components, fixture.Services.ItemCatalog, PlayerEntityId, ShopEntityId, PlayerEntityId, [stackInstanceId], amount, fixture.World)).Refusal,
                                isPurchase
                                    ? fixture.Services.ShopCommands.GetPurchaseRefusal(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId], amount)
                                    : fixture.Services.ShopCommands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, [stackInstanceId], amount),
                                $"the refusal is the priced deal's: {situation}, {amount}");
                        }

                        Assert.AreEqual(move.CanMoveWhole, cell.DealableQuantity is null, situation);
                        Assert.AreEqual(move.MostQuantity, cell.DealableQuantity ?? dealt, situation);
                        Assert.AreEqual(move.PriceOf!(TransferAmount.Whole), cell.TotalPrice, situation);
                        if (cell.DealableQuantity is > 0 and { } part)
                        {
                            Assert.AreEqual(move.PriceOf!(TransferAmount.Exactly(part)), cell.DealablePrice, situation);
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void BuyingWhatACellSaysCanBeAfforded_CostsWhatItSays()
    {
        var fixture = Build(playerGold: 100);
        var stackInstanceId = Give(fixture, ShopEntityId, 20);
        var cell = fixture.Grid(ShopEntityId).Cell;
        var quantity = cell.DealableQuantity!.Value;
        var price = cell.DealablePrice;
        Assert.IsTrue(quantity is > 0 and < 20);

        Assert.IsTrue(fixture.Services.ShopCommands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId], TransferAmount.Exactly(quantity)));

        Assert.AreEqual(100 - price, fixture.Components.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerEntityId).Gold);
    }

    [TestMethod]
    public void OnlyTheCountIsGrey_WhilePartOfAStackCanBeDealt()
    {
        var fixture = Build(playerGold: 100);
        Give(fixture, ShopEntityId, 20);
        var grid = fixture.Grid(ShopEntityId);

        Assert.AreEqual(Color.Gray, grid.Cell.QuantityColor);
        Assert.IsGreaterThan(0, grid.Cell.DealableQuantity!.Value);

        fixture.SetGold(PlayerEntityId, 10_000);
        Assert.AreEqual(Color.White, grid.UpdatedCell().QuantityColor);
    }

    [TestMethod]
    public void AtTheShopsCap_AStackIsRefused_InTheInventoryAndTheTradeColumn_ButCanBeStaged()
    {
        var fixture = Build();
        Give(fixture, ShopEntityId, ItemCap);
        Give(fixture, PlayerEntityId, 5);
        Give(fixture, PlayerOfferEntityId, 5);

        var cell = fixture.Grid(PlayerEntityId).Cell;
        Assert.AreEqual(0, cell.DealableQuantity);
        Assert.IsTrue(cell.CanStageInTrade);
        Assert.AreEqual(0, fixture.Grid(PlayerOfferEntityId, isTradeShopSide: false).Cell.DealableQuantity);
    }

    [TestMethod]
    public void ATradeColumnsCap_CountsWhatTheShopHasStaged()
    {
        var fixture = Build();
        Give(fixture, ShopEntityId, ItemCap - 5);
        Give(fixture, PlayerOfferEntityId, 5);
        var column = fixture.Grid(PlayerOfferEntityId, isTradeShopSide: false);
        Assert.IsNull(column.Cell.DealableQuantity);

        Give(fixture, ShopOfferEntityId, 5);

        Assert.AreEqual(0, column.UpdatedCell().DealableQuantity);
    }

    [TestMethod]
    public void ATradeColumn_IsNeverGreyForLackOfGold()
    {
        var fixture = Build(playerGold: 0, shopGold: 0);
        Give(fixture, PlayerOfferEntityId, 5);
        Give(fixture, ShopOfferEntityId, 5);

        Assert.IsNull(fixture.Grid(PlayerOfferEntityId, isTradeShopSide: false).Cell.DealableQuantity);
        Assert.IsNull(fixture.Grid(ShopOfferEntityId, isTradeShopSide: true).Cell.DealableQuantity);
    }

    [TestMethod]
    public void EachSidesGold_BringsTheCellUpToDate()
    {
        var fixture = Build();
        Give(fixture, ShopEntityId, 5);
        Give(fixture, PlayerEntityId, 5);
        var shopGrid = fixture.Grid(ShopEntityId);
        var playerGrid = fixture.Grid(PlayerEntityId);
        Assert.IsNull(shopGrid.Cell.DealableQuantity);
        Assert.IsNull(playerGrid.Cell.DealableQuantity);

        fixture.SetGold(PlayerEntityId, 0);
        fixture.SetGold(ShopEntityId, 0);

        Assert.AreEqual(0, shopGrid.UpdatedCell().DealableQuantity);
        Assert.AreEqual(0, playerGrid.UpdatedCell().DealableQuantity);
    }

    [TestMethod]
    public void GoldStagedInTheTrade_StillCounts_ForTheCellAndTheMenu()
    {
        var fixture = Build(playerGold: 1000);
        var stackInstanceId = Give(fixture, ShopEntityId, 5);
        var grid = fixture.Grid(ShopEntityId);

        fixture.Services.CurrencyCommands.MoveCurrency(PlayerEntityId, PlayerOfferEntityId, CurrencyType.Gold, TransferAmount.Whole);

        Assert.IsNull(grid.UpdatedCell().DealableQuantity);
        Assert.IsTrue(fixture.Moves.Purchase(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId]).CanMoveWhole);
    }

    [TestMethod]
    public void GoldAddedStraightToATradeColumn_BringsTheCellUpToDate()
    {
        var fixture = Build(playerGold: 0);
        Give(fixture, ShopEntityId, 5);
        var grid = fixture.Grid(ShopEntityId);
        Assert.AreEqual(0, grid.Cell.DealableQuantity);

        fixture.Components.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        Assert.IsNull(grid.UpdatedCell().DealableQuantity);
    }

    [TestMethod]
    public void StagingTheShopsStock_ChangesThePlayersPriceAtOnce_ToWhatASalePays()
    {
        var fixture = Build();
        var shopStack = Give(fixture, ShopEntityId, 28);
        var playerStack = Give(fixture, PlayerEntityId, 5);
        var grid = fixture.Grid(PlayerEntityId);
        var priceBefore = grid.Cell.TotalPrice;

        fixture.Services.InventoryCommands.MoveTradeOfferUnits(ShopEntityId, ShopOfferEntityId, shopStack, TransferAmount.Whole);
        var priceAfter = grid.UpdatedCell().TotalPrice;

        Assert.AreNotEqual(priceBefore, priceAfter);
        Assert.IsTrue(fixture.Services.ShopCommands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, [playerStack], TransferAmount.Whole));
        Assert.AreEqual(1000 + priceAfter, fixture.Components.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerEntityId).Gold);
    }

    [TestMethod]
    public void Charisma_BringsThePriceUpToDate()
    {
        var fixture = Build();
        fixture.Components.Merge(PlayerEntityId, AbilityScoreTestPools.Score(AbilityScoreType.Charisma, baseValue: 1, total: 1));
        Give(fixture, ShopEntityId, 20);
        var grid = fixture.Grid(ShopEntityId);
        var priceBefore = grid.Cell.TotalPrice;

        AbilityScoreEffects.SetBaseValue(fixture.Components, new EventBus(), PlayerEntityId, AbilityScoreType.Charisma, 300);

        Assert.IsLessThan(priceBefore, grid.UpdatedCell().TotalPrice);
    }

    [TestMethod]
    public void AShopThatStopsTrading_RefusesEverything()
    {
        var fixture = Build();
        Give(fixture, PlayerEntityId, 5);
        var grid = fixture.Grid(PlayerEntityId);
        Assert.IsNull(grid.Cell.DealableQuantity);

        fixture.Components.GetPackedPool<DeadComponent>().Add(ShopEntityId, default);

        var cell = grid.UpdatedCell();
        Assert.AreEqual(0, cell.DealableQuantity);
        Assert.IsFalse(cell.CanStageInTrade);
    }

    [TestMethod]
    public void AnUpdateInWhichNothingChanged_WorksNothingOut()
    {
        const int Untouched = 77;
        var fixture = Build();
        Give(fixture, PlayerEntityId, 5);
        var grid = fixture.Grid(PlayerEntityId);
        grid.UpdatedCell().DealableQuantity = Untouched;

        Assert.AreEqual(Untouched, grid.UpdatedCell().DealableQuantity);

        fixture.SetGold(ShopEntityId, 999);
        Assert.IsNull(grid.UpdatedCell().DealableQuantity);
    }

    [TestMethod]
    public void AnUpdateInWhichNothingChanged_AllocatesNothing()
    {
        var fixture = Build(playerGold: 100);
        Give(fixture, ShopEntityId, 20);
        var grid = fixture.Grid(ShopEntityId);
        var gameTime = new GameTime();
        for (var warmup = 0; warmup < 200; warmup++)
        {
            grid.Content.Update(gameTime);
        }

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var update = 0; update < 100; update++)
        {
            grid.Content.Update(gameTime);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
    }

    [TestMethod]
    public void ClosingTheShop_LeavesNothingGrey()
    {
        var fixture = Build(shopGold: 0);
        Give(fixture, PlayerEntityId, 5);
        var grid = fixture.Grid(PlayerEntityId);
        Assert.AreEqual(0, grid.Cell.DealableQuantity);

        fixture.MapViewState.OpenShopEntityId = null;
        grid.Content.Update(new GameTime());

        Assert.IsNull(grid.Window.ChildElements.OfType<InventoryItemStackCell>().Single().DealableQuantity);
    }

    [TestMethod]
    public void TheLongestCountAndPrice_FitACard()
    {
        var font = TestFonts.Shared.GetFont((int)(InventoryGridContent.CellSize.Y * GameFontChromeFraction));
        const float SpriteAndPadding = 36 + 4;
        const float Borders = 4;
        var rowWidth = InventoryGridContent.CellSize.X * InventoryGridContent.ShopCellWidthMultiplier - SpriteAndPadding - Borders - GlowRenderer.FadeRingCount;

        Assert.IsLessThan(rowWidth, font.MeasureString("999/1000").X + font.MeasureString(" 99999/999999G").X);
    }

    /// <summary>The card's bottom row is drawn at three quarters of the quantity's size.</summary>
    private static float GameFontChromeFraction => global::Presentation.UI.Chrome.GameFontChrome.InventoryStackQuantityFontFraction * 0.75f;

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(false, DisplayName = "One item")]
    [DataRow(true, DisplayName = "Every item different")]
    public void WorkingOutTwoHundredPartlyAffordableStacks_TakesPartOfAFrame(bool isEveryItemDifferent)
    {
        const int StackCount = 200;
        const int StackSize = 20;
        const int Repeats = 200;
        var fixture = Build(playerGold: 100, shopGold: 100);
        foreach (var entityId in new[] { PlayerEntityId, ShopEntityId })
        {
            fixture.Components.Merge(entityId, new MaxStackSizeComponent(StackSize));
            if (!isEveryItemDifferent)
            {
                Give(fixture, entityId, StackCount * StackSize);
                continue;
            }

            for (var index = 0; index < StackCount; index++)
            {
                var itemId = new Guid(index + 1, 0, 0, new byte[8]);
                fixture.Services.ItemCatalog.Register(new ItemDefinition(itemId, $"Item {index}", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
                InventoryActions.AddItem(fixture.Components, entityId, itemId, StackSize);
            }
        }

        var grid = fixture.Grid(ShopEntityId);
        Assert.HasCount(StackCount, grid.Window.ChildElements.OfType<ShopItemStackCell>().ToList());
        Assert.IsTrue(grid.Window.ChildElements.OfType<ShopItemStackCell>().All(cell => cell.DealableQuantity is > 0 and < StackSize));

        var fastestMilliseconds = double.MaxValue;
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            fixture.SetGold(PlayerEntityId, 101 + repeat % 2);
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            grid.Content.Update(new GameTime());
            fastestMilliseconds = Math.Min(fastestMilliseconds, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        Console.WriteLine($"One pass over {StackCount} partly affordable stacks, every item different {isEveryItemDifferent}: {fastestMilliseconds:0.000} ms");
        Assert.IsLessThan(8.0, fastestMilliseconds);
    }
}
