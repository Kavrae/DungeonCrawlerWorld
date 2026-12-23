using Engine.ECS.Components;
using Engine.Math;
using Game.Blueprints.Objects;
using Game.Bootstrap;
using Game.Content;
using Game.Floors;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Death;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Containers;

/// <summary>Opened chests kept in a neighborhood's record as it unloads and opened again as it loads, through the module's own event subscriptions.</summary>
[TestClass]
public sealed class OpenedContainerKeepingTests
{
    private static readonly Vector3Int ChestTile = new(10, 10, (int)MapLayer.Ground);

    private sealed record Harness(GameBuildPassResult Build, NeighborhoodRecord Record)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public LootCommands LootCommands => new(Components, Build.Context.Items, Build.World);

        public int SpawnChest(Vector3Int tile) =>
            Build.Factory.Spawn(SpawnRequest.At(Build.Context.Definitions.GetId(TreasureChest.Id), tile) with { Seed = 1 });

        public bool IsOpened(int entityId) => Components.GetPackedPool<LootedComponent>().Has(entityId);

        public CurrencyComponent CurrencyOf(int entityId) => Components.GetPackedPool<CurrencyComponent>().GetReadonly(entityId);

        public List<InventoryItemStackComponent> StacksOf(int entityId)
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
            return stacks;
        }

        public void Unload()
        {
            Build.EcsContext.EventBus.Publish(new NeighborhoodUnloadingEvent(0, 0, Record));
            foreach (var container in Components.GetPackedPool<ContainerComponent>().EntityIds.ToArray())
            {
                Build.EcsContext.EntityManager.DestroyEntity(container);
            }

            Build.EcsContext.EventBus.Publish(new NeighborhoodUnloadedEvent(0, 0));
        }

        /// <summary>Loads the neighborhood with a fresh chest at tile, as its population would bring one back.</summary>
        public int LoadWithChestAt(Vector3Int tile)
        {
            var chest = SpawnChest(tile);
            Build.EcsContext.EventBus.Publish(new NeighborhoodPopulatedEvent(0, 0, Record));
            return chest;
        }
    }

    private static Harness CreateHarness()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(ChestTile);
        return new Harness(build, new NeighborhoodRecord(0, 0, seed: 1));
    }

    [TestMethod]
    public void AnOpenedChest_ComesBackOpened_HoldingWhatWasLeftInIt()
    {
        var harness = CreateHarness();
        var chest = harness.SpawnChest(ChestTile);
        harness.LootCommands.MarkLooted(chest);
        harness.Components.GetMultiPool<InventoryItemStackComponent>().Remove(chest);
        var leftStackId = InventoryActions.AddItem(harness.Components, chest, BuiltInItemIds.HealthPotion, quantity: 2);
        harness.Components.Merge(chest, new CurrencyComponent(gold: 77, credits: 3));

        harness.Unload();
        var restored = harness.LoadWithChestAt(ChestTile);

        Assert.IsTrue(harness.IsOpened(restored));
        var stack = Assert.ContainsSingle(harness.StacksOf(restored));
        Assert.AreEqual(leftStackId, stack.StackInstanceId);
        Assert.AreEqual(2, stack.Quantity);
        Assert.AreEqual(77, harness.CurrencyOf(restored).Gold);
        Assert.AreEqual(3, harness.CurrencyOf(restored).Credits);
        Assert.IsEmpty(harness.Record.KeptOpenedContainers);
    }

    [TestMethod]
    public void AnEmptiedChest_ComesBackOpenedAndEmpty()
    {
        var harness = CreateHarness();
        var chest = harness.SpawnChest(ChestTile);
        harness.LootCommands.MarkLooted(chest);
        harness.Components.GetMultiPool<InventoryItemStackComponent>().Remove(chest);
        harness.Components.Merge(chest, new CurrencyComponent(gold: 0, credits: 0));

        harness.Unload();
        var restored = harness.LoadWithChestAt(ChestTile);

        Assert.IsTrue(harness.IsOpened(restored));
        Assert.IsEmpty(harness.StacksOf(restored));
        Assert.AreEqual(0, harness.CurrencyOf(restored).Gold);
    }

    [TestMethod]
    public void AnUnopenedChest_IsNotKept_AndComesBackClosedAndFull()
    {
        var harness = CreateHarness();
        harness.SpawnChest(ChestTile);

        harness.Unload();
        Assert.IsEmpty(harness.Record.KeptOpenedContainers);
        var fresh = harness.LoadWithChestAt(ChestTile);

        Assert.IsFalse(harness.IsOpened(fresh));
        Assert.IsNotEmpty(harness.StacksOf(fresh));
    }

    [TestMethod]
    public void AChestOnAnotherTile_IsLeftClosed()
    {
        var harness = CreateHarness();
        harness.LootCommands.MarkLooted(harness.SpawnChest(ChestTile));

        harness.Unload();
        var other = harness.LoadWithChestAt(new Vector3Int(ChestTile.X + 1, ChestTile.Y, ChestTile.Z));

        Assert.IsFalse(harness.IsOpened(other));
        Assert.IsNotEmpty(harness.StacksOf(other));
        Assert.IsEmpty(harness.Record.KeptOpenedContainers);
    }

    [TestMethod]
    public void AnOpenedChestDestroyedOutsideAnUnload_IsNotKept()
    {
        var harness = CreateHarness();
        var chest = harness.SpawnChest(ChestTile);
        harness.LootCommands.MarkLooted(chest);

        harness.Build.EcsContext.EntityManager.DestroyEntity(chest);
        harness.Unload();

        Assert.IsEmpty(harness.Record.KeptOpenedContainers);
    }
}
