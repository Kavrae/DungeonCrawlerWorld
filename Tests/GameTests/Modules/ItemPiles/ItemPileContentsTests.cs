using Engine.Content;
using Engine.ECS.Components;
using Engine.Math;
using Engine.Text;
using Game.Blueprints.Objects;
using Game.Bootstrap;
using Game.Content;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.ItemPiles.Components;
using Game.Spawning;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Modules.ItemPiles;

/// <summary>A pile holding one kind of item looks like that item and is called what it is; any other pile is an Item Pile.</summary>
[TestClass]
public sealed class ItemPileContentsTests
{
    private static readonly Vector3Int PileTile = new(10, 10, (int)MapLayer.Ground);

    private sealed record Harness(GameBuildPassResult Build, int Pile)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public ItemCatalog Items => Build.Context.Items;

        public ItemPileContents Contents => new(Components, Items);

        public EntityNaming Naming => Build.Context.EntityNaming;

        public MapViewQuery MapView => new(Build.World, Components, Build.Context.Terrain, Build.Context.Definitions, Items, Build.Context.SimulationClock, Game.Modules.Sight.SeesEverything.Instance);

        public EntityVisualView Look(int entityId)
        {
            Assert.IsTrue(MapView.TryGetVisual(entityId, out var visual));
            return visual;
        }

        public int Spawn(Guid blueprintId) => Build.Factory.Spawn(SpawnRequest.At(Build.Context.Definitions.GetId(blueprintId), PileTile));
    }

    private static Harness CreateHarness(ContentLayers? content = null)
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100, content: content);
        build.Context.ProcessingTierResolver.SetReferencePosition(PileTile);
        return new Harness(build, build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(ItemPile.Id), PileTile)));
    }

    private static void AssertLooksLikeTheIdol(Harness harness, int pile)
    {
        var idol = harness.Items.Get(BuiltInItemIds.ToxicIdol);
        Assert.AreEqual(idol.Name, harness.Naming.NameOf(pile));
        Assert.AreEqual(FormattedText.Parse(idol.Description), harness.Naming.DescriptionOf(pile));
        Assert.AreEqual(new EntityVisualView(idol.SpriteId, 0, idol.Glyph, idol.GlyphColor, IsDead: false, IsItem: true), harness.Look(pile));
    }

    private static void AssertLooksLikeAPile(Harness harness)
    {
        Assert.AreEqual(ItemPile.Name, harness.Naming.NameOf(harness.Pile));
        Assert.AreEqual(BuiltInSpriteIds.LootBag, harness.Look(harness.Pile).SpriteId);
        Assert.IsFalse(harness.Look(harness.Pile).IsItem);
    }

    [TestMethod]
    public void APile_LooksLikeItsOnlyItem_UntilAnotherJoinsIt_AndAgainOnceThatLeaves()
    {
        var harness = CreateHarness();
        AssertLooksLikeAPile(harness);

        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 3);
        AssertLooksLikeTheIdol(harness, harness.Pile);

        var otherStackId = InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.DreadIdol, quantity: 1);
        AssertLooksLikeAPile(harness);

        InventoryActions.RemoveOneUnit(harness.Components, harness.Pile, otherStackId);
        AssertLooksLikeTheIdol(harness, harness.Pile);
    }

    [TestMethod]
    public void AnItemWithAMapSprite_LiesOnTheGroundAsIt_AndKeepsItsIconSprite()
    {
        var idol = TestContent.Item(BuiltInItemIds.ToxicIdol) with { MapSpriteId = BuiltInSpriteIds.Chest };
        var layer = ContentLayer.FromText("Edited", ContentLayerKind.Mod, new Dictionary<string, string> { [GameContent.ItemsFileName] = $"{ContentTable.Header(GameContent.ItemsTable)}\n{ContentTable.WriteLine(idol, TestContent.Types)}\n" });
        var harness = CreateHarness(TestContent.Layers.With(layer));

        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 1);
        Assert.AreEqual(new EntityVisualView(BuiltInSpriteIds.Chest, 0, idol.Glyph, idol.GlyphColor, IsDead: false, IsItem: true), harness.Look(harness.Pile));
        Assert.AreEqual(idol.SpriteId, harness.Items.Get(BuiltInItemIds.ToxicIdol).SpriteId);

        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.DreadIdol, quantity: 1);
        AssertLooksLikeAPile(harness);
    }

    [TestMethod]
    public void ALoneTome_WhichNoCatalogHolds_LooksLikeItselfAndIsCalledWhatItIs()
    {
        var harness = CreateHarness();
        var spells = harness.Build.Context.Actions;
        var tome = Tomes.Create(spells.Get(BuiltInActionIds.Heal));
        InventoryActions.AddItemWithOverride(harness.Components, harness.Pile, tome, quantity: 2);

        Assert.AreEqual(tome.Name, harness.Naming.NameOf(harness.Pile));
        Assert.AreEqual(FormattedText.Parse(tome.Description), harness.Naming.DescriptionOf(harness.Pile));
        Assert.AreEqual(new EntityVisualView(BuiltInSpriteIds.TomeOnTheGround, 0, tome.Glyph, tome.GlyphColor, IsDead: false, IsItem: true), harness.Look(harness.Pile));

        Tomes.Grant(harness.Components, harness.Pile, spells.Get(BuiltInActionIds.Torch));
        AssertLooksLikeAPile(harness);
    }

    [TestMethod]
    public void ALitAndAnUnlitUnit_AreOneItem()
    {
        var harness = CreateHarness();
        var idolStackId = InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 2);
        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, harness.Pile, idolStackId, out _));
        Assert.AreEqual(2, harness.Components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(harness.Pile), "Sanity check: one lit stack and one unlit.");

        AssertLooksLikeTheIdol(harness, harness.Pile);
    }

    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(0, 1)]
    public void AnItemWithGoldOrCredits_IsAPile(int gold, int credits)
    {
        var harness = CreateHarness();
        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 1);
        harness.Components.Merge(harness.Pile, new CurrencyComponent(gold: 0, credits: 0));
        AssertLooksLikeTheIdol(harness, harness.Pile);

        harness.Components.Merge(harness.Pile, new CurrencyComponent(gold, credits));

        AssertLooksLikeAPile(harness);
    }

    [TestMethod]
    public void AnItemNoCatalogHolds_IsAPile()
    {
        var harness = CreateHarness();
        InventoryActions.AddItem(harness.Components, harness.Pile, Guid.NewGuid(), quantity: 1);

        Assert.IsFalse(harness.Contents.TryGetOnlyItem(harness.Pile, out _));
        AssertLooksLikeAPile(harness);
    }

    [TestMethod]
    public void APilesOwnNameAndSprite_WinOverItsItems()
    {
        var harness = CreateHarness();
        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 1);
        harness.Components.Merge(harness.Pile, new DisplayTextComponent("Offering", "Left here."));
        harness.Components.Merge(harness.Pile, new SpriteComponent(BuiltInSpriteIds.Chest, seed: 1));

        Assert.AreEqual("Offering", harness.Naming.NameOf(harness.Pile));
        Assert.AreEqual(BuiltInSpriteIds.Chest, harness.Look(harness.Pile).SpriteId);
    }

    [TestMethod]
    public void AChestHoldingOneItem_IsStillAChest()
    {
        var harness = CreateHarness();
        var chest = harness.Spawn(TreasureChest.Id);
        harness.Components.GetMultiPool<InventoryItemStackComponent>().Remove(chest);
        harness.Components.Merge(chest, new CurrencyComponent(gold: 0, credits: 0));
        InventoryActions.AddItem(harness.Components, chest, BuiltInItemIds.ToxicIdol, quantity: 1);

        Assert.IsFalse(harness.Naming.TryGetOnlyItemShown(chest, out _));
        Assert.AreEqual(BuiltInSpriteIds.Chest, harness.Look(chest).SpriteId);
    }

    [TestMethod]
    public void APile_ShowsNoLootBag_WhateverItHolds()
    {
        var harness = CreateHarness();
        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 1);
        Assert.AreEqual(LootBagState.None, harness.MapView.GetStatus(harness.Pile).LootBag);

        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.DreadIdol, quantity: 1);
        Assert.AreEqual(LootBagState.None, harness.MapView.GetStatus(harness.Pile).LootBag);
        Assert.IsTrue(harness.MapView.GetStatus(harness.Pile).IsContainer);
    }

    [TestMethod]
    public void APilePutBackAfterItsNeighborhoodUnloads_StillLooksLikeItsItem()
    {
        var harness = CreateHarness();
        InventoryActions.AddItem(harness.Components, harness.Pile, BuiltInItemIds.ToxicIdol, quantity: 1);
        var record = new NeighborhoodRecord(0, 0, seed: 1);
        var eventBus = harness.Build.EcsContext.EventBus;
        eventBus.Publish(new NeighborhoodUnloadingEvent(0, 0, record));
        harness.Build.EcsContext.EntityManager.DestroyEntity(harness.Pile);
        eventBus.Publish(new NeighborhoodUnloadedEvent(0, 0));

        eventBus.Publish(new NeighborhoodPopulatedEvent(0, 0, record));

        AssertLooksLikeTheIdol(harness, harness.Components.GetPackedPool<ItemPileComponent>().EntityIds[0]);
    }
}
