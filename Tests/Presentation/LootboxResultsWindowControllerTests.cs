using Engine.Math;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.Tags;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using Presentation.UI.Lootboxes;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Where the loot box results window opens, and how big.</summary>
[TestClass]
[DoNotParallelize]
public sealed class LootboxResultsWindowControllerTests
{
    private static readonly ItemDefinition Potion = new(Guid.NewGuid(), "Potion", SpriteId: null, Glyph: "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: []);

    private static readonly IReadOnlyList<OpenedLootboxGroup> OneGroup = Groups(1);

    private static IReadOnlyList<OpenedLootboxGroup> Groups(int count) =>
        [.. Enumerable.Repeat(new OpenedLootboxGroup(new LootboxKind(LootboxTypes.Alchemist.Id, ItemRarity.Bronze), 1, [new GrantedItem(Potion.Id, 1, 1)]), count)];

    private static (LootboxResultsWindowController LootboxResults, ContextMenuController ContextMenus) Build()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(Potion);
        var lootboxCatalog = new LootboxCatalog(itemCatalog);
        lootboxCatalog.Register(LootboxTypes.Alchemist);

        var fontService = TestFonts.Shared;
        var pool = TestGameElementPools.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        pool.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(pool, fontService), spriteSheetService));
        pool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(pool, fontService)));
        var layers = new UiLayerStack();
        var tooltipController = new TooltipController();
        tooltipController.Initialize(pool, layers);
        var contextMenus = TestElementPoolServiceFactory.CreateContextMenuController(pool, layers);

        var map = TestMapWindows.Create(20, 20, 1, new Vector3Int(5, 5, 0));
        var placedWindows = TestPlayerSettings.NewPlacedWindows();
        var itemWindows = new ElementGroup();
        var inventory = new InventoryWindowController(pool, map.World, new InventoryView(map.ComponentManager, itemCatalog, map.World), map.MapWindow, contextMenus, itemWindows, placedWindows);
        inventory.Initialize(layers);
        var lootboxResults = new LootboxResultsWindowController(pool, lootboxCatalog, itemCatalog, tooltipController, contextMenus, inventory, map.MapWindow, map.World, itemWindows, placedWindows);
        lootboxResults.Initialize(layers);
        return (lootboxResults, contextMenus);
    }

    [TestMethod]
    public void TheWindow_OpensWhereItWasLeft_AtTheSizeItsContentsNeed()
    {
        var (lootboxResults, _) = Build();
        lootboxResults.Show(OneGroup);
        var sizeForOne = lootboxResults.Window!.CurrentSize;
        TestWindowPlaces.LeaveAt(lootboxResults.Window!, new Vector2(41, 43), sizeForOne + new Vector2(60, 70));

        lootboxResults.Show(Groups(2));
        Assert.AreEqual(new Vector2(41, 43), lootboxResults.Window!.RelativePosition);
        Assert.AreEqual(sizeForOne.X, lootboxResults.Window!.CurrentSize.X);
        Assert.IsGreaterThan(sizeForOne.Y, lootboxResults.Window!.CurrentSize.Y);

        lootboxResults.Close();
        lootboxResults.Show(OneGroup);
        Assert.AreEqual(new Vector2(41, 43), lootboxResults.Window!.RelativePosition);
        Assert.AreEqual(sizeForOne, lootboxResults.Window!.CurrentSize);
    }

    [TestMethod]
    public void ResetPlacement_PutsTheWindowBackWhereItOpened_AtTheSizeItHas()
    {
        var (lootboxResults, contextMenus) = Build();
        lootboxResults.Show(OneGroup);
        var window = lootboxResults.Window!;
        var defaultPosition = window.RelativePosition;
        var size = window.CurrentSize - new Vector2(20, 30);
        TestWindowPlaces.LeaveAt(window, new Vector2(41, 43), size);

        TestWindowPlaces.ResetPlacement(window, contextMenus);

        Assert.AreEqual(defaultPosition, window.RelativePosition);
        Assert.AreEqual(size, window.CurrentSize);
    }
}
