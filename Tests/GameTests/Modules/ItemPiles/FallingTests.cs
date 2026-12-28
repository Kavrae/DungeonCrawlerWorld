using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints.Composites;
using Game.Blueprints.NPCs.Generic;
using Game.Blueprints.Objects;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Death;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.ItemPiles;

/// <summary>What falls out of the air: things dropped while flying, and creatures killed while flying, through the real module build.</summary>
[TestClass]
public sealed class FallingTests
{
    private static readonly Vector3Int PlayerPosition = new(10, 10, (int)MapLayer.Flying);
    private static readonly Vector3Int AdjacentTile = new(11, 10, (int)MapLayer.Flying);
    private static readonly Vector3Int LandingTile = new(11, 10, (int)MapLayer.Ground);

    private sealed class Harness
    {
        private long _frame;

        public required GameBuildPassResult Build { get; init; }

        public required int PlayerEntityId { get; init; }

        public required ItemDrops Drops { get; init; }

        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public PackedComponentPool<ActionLockComponent> ActionLocks => Components.GetPackedPool<ActionLockComponent>();

        public bool IsPlayerLocked => ActionLockGate.IsBlocked(ActionLocks, PlayerEntityId, Build.Context.SimulationClock.CurrentFrame);

        public int PileAt(Vector3Int tile) => Drops.TryFindPileAt(tile, out var pileEntityId) ? pileEntityId : -1;

        public List<InventoryItemStackComponent> StacksOf(int entityId)
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
            return stacks;
        }

        public uint GiveItem(ushort quantity) => InventoryActions.AddItem(Components, PlayerEntityId, Guid.NewGuid(), quantity);

        public ItemDropRefusal Drop(ItemDrop drop) => Drops.TryDrop(PlayerEntityId, drop, AdjacentTile);

        public int Spawn(Guid blueprintId, Vector3Int position) =>
            Build.Factory.Spawn(SpawnRequest.At(Build.Context.Definitions.GetId(blueprintId), position) with { Seed = 1 });

        public float HealthOf(int entityId)
        {
            var services = Build.Context.EffectServices;
            Assert.IsTrue(HealthQueries.TryGetTotals(services.Health, services.BodyParts, services.StatModifiers, entityId, out var current, out _));
            return current;
        }

        public Vector3Int PositionOf(int entityId) => Components.GetDirectPool<TransformComponent>().GetReadonly(entityId).Position;

        public void Kill(int entityId)
        {
            Build.EcsContext.EventBus.Publish(new EntityDiedEvent(entityId, ActionSource.Admin));
            Build.EcsContext.EventBus.DispatchBuffered<EntityDiedEvent>();
            Assert.IsTrue(Components.GetPackedPool<DeadComponent>().Has(entityId));
        }

        public void PutWallAt(Vector3Int tile) =>
            Build.World.SetStructure(tile, new TerrainCell(Build.World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

        public void RunFrames(int count)
        {
            for (var index = 0; index < count; index++)
            {
                _frame++;
                Build.EcsContext.SystemManager.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, false, _frame));
            }
        }
    }

    private static Harness CreateHarness()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(PlayerPosition);
        var player = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Player.Id), PlayerPosition) with { Seed = 1, Size = new Vector2Byte(1, 1) });
        build.EcsContext.ComponentManager.GetMultiPool<InventoryItemStackComponent>().Remove(player);
        build.World.PlayerEntityId = player;
        var harness = new Harness { Build = build, PlayerEntityId = player, Drops = ItemPilesModule.ItemDropsFor(build.Context) };
        harness.RunFrames(1);
        harness.ActionLocks.TrySet(player, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        return harness;
    }

    [TestMethod]
    public void ADropInTheAir_LandsInAPileOnTheGroundBelow()
    {
        var harness = CreateHarness();
        var stackId = harness.GiveItem(quantity: 3);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.WholeStackOf(stackId)));

        Assert.AreEqual(3, harness.StacksOf(harness.PileAt(LandingTile)).Single().Quantity);
        Assert.AreEqual(-1, harness.PileAt(AdjacentTile), "Nothing is left lying in the air.");
        Assert.IsEmpty(harness.StacksOf(harness.PlayerEntityId));
    }

    [TestMethod]
    public void ADropInTheAir_JoinsThePileBelow()
    {
        var harness = CreateHarness();
        var pile = harness.Spawn(ItemPile.Id, LandingTile);
        var stackId = harness.GiveItem(quantity: 1);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.WholeStackOf(stackId)));

        Assert.AreEqual(pile, harness.PileAt(LandingTile));
        Assert.HasCount(1, harness.StacksOf(pile));
    }

    [TestMethod]
    public void ADropInTheAir_LandsBesideAChest_NeverInIt()
    {
        var harness = CreateHarness();
        var chest = harness.Spawn(TreasureChest.Id, LandingTile);
        var chestStackCount = harness.StacksOf(chest).Count;
        var chestHealth = harness.HealthOf(chest);
        var stackId = harness.GiveItem(quantity: 1);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.WholeStackOf(stackId)));

        Assert.HasCount(chestStackCount, harness.StacksOf(chest));
        Assert.AreEqual(chestHealth, harness.HealthOf(chest), "Only creatures are hit.");
        Assert.HasCount(1, harness.StacksOf(harness.PileAt(LandingTile)));
    }

    [TestMethod]
    public void ACorpseInTheAir_NeverTakesADrop()
    {
        var harness = CreateHarness();
        var corpse = harness.Spawn(Fairy.Id, AdjacentTile);
        harness.Components.Merge(corpse, new DeadComponent(ActionSource.Admin, DiedAtFrame: 0));

        Assert.AreEqual(DropReceiverKind.Ground, new DropReceivers(harness.Components, harness.Build.Context.PlayerSight).FindAt(harness.PlayerEntityId, harness.Build.World, AdjacentTile, out _));
    }

    [TestMethod]
    public void AWallBelow_RefusesTheDrop_ChangingNothing()
    {
        var harness = CreateHarness();
        harness.PutWallAt(LandingTile);
        var stackId = harness.GiveItem(quantity: 1);

        Assert.AreEqual(ItemDropRefusal.NothingToLandOn, harness.Drop(ItemDrop.WholeStackOf(stackId)));

        Assert.HasCount(1, harness.StacksOf(harness.PlayerEntityId));
        Assert.IsFalse(harness.IsPlayerLocked);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(20)]
    public void ADropInTheAir_HitsTheCreatureBelowOnce_WhateverTheQuantity(int quantity)
    {
        var harness = CreateHarness();
        var dummy = harness.Spawn(TestDummyBlueprint.Id, LandingTile);
        var healthBefore = harness.HealthOf(dummy);
        var stackId = harness.GiveItem((ushort)quantity);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.WholeStackOf(stackId)));

        Assert.AreEqual(FallingDrops.Damage, healthBefore - harness.HealthOf(dummy), 0.01f);
    }

    [TestMethod]
    public void AFallingItemsHit_IsReducedByTheCreaturesOwnToughness()
    {
        var harness = CreateHarness();
        var goblin = harness.Spawn(Goblin.Id, LandingTile);
        var healthBefore = harness.HealthOf(goblin);
        var stackId = harness.GiveItem(quantity: 1);

        harness.Drop(ItemDrop.WholeStackOf(stackId));

        Assert.AreEqual(FallingDrops.Damage - 1, healthBefore - harness.HealthOf(goblin), 0.01f);
    }

    [TestMethod]
    public void ADropInTheAir_HurtsNeitherTheDropperNorACorpseBelow()
    {
        var harness = CreateHarness();
        var corpse = harness.Spawn(Goblin.Id, LandingTile);
        harness.Kill(corpse);
        var corpseHealth = harness.HealthOf(corpse);
        var playerHealth = harness.HealthOf(harness.PlayerEntityId);
        var stackId = harness.GiveItem(quantity: 1);

        harness.Drop(ItemDrop.WholeStackOf(stackId));

        Assert.AreEqual(corpseHealth, harness.HealthOf(corpse));
        Assert.AreEqual(playerHealth, harness.HealthOf(harness.PlayerEntityId));
    }

    [TestMethod]
    public void AKillByAFallingItem_IsTheDroppers()
    {
        var harness = CreateHarness();
        var goblin = harness.Spawn(Goblin.Id, LandingTile);
        ActionSource? killedBy = null;
        harness.Build.EcsContext.EventBus.Subscribe<EntityDiedEvent>(died => killedBy = died.EntityId == goblin ? died.Source : killedBy);
        var stackId = harness.GiveItem(quantity: 200);

        for (var index = 0; index < 200 && killedBy is null; index++)
        {
            harness.Drop(ItemDrop.OneUnitOf(stackId));
            harness.Build.EcsContext.EventBus.DispatchBuffered<EntityDiedEvent>();
            harness.ActionLocks.TrySet(harness.PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        }

        Assert.IsNotNull(killedBy);
        Assert.IsTrue(killedBy.Value.IsEntity(harness.Build.Context.PlayerQuery.PlayerEntityKey));
    }

    [TestMethod]
    public void ADropInTheAir_TakesTheActionLock_AndWaitsForIt()
    {
        var harness = CreateHarness();
        var stackId = harness.GiveItem(quantity: 2);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.OneUnitOf(stackId)));
        Assert.IsTrue(harness.IsPlayerLocked);
        Assert.AreEqual(ItemDropRefusal.ActionLocked, harness.Drop(ItemDrop.OneUnitOf(stackId)));

        harness.RunFrames(60);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.OneUnitOf(stackId)));
    }

    [TestMethod]
    public void CurrencyDroppedInTheAir_FallsToo()
    {
        var harness = CreateHarness();
        harness.Components.GetPackedPool<CurrencyComponent>().Remove(harness.PlayerEntityId);
        harness.Components.Merge(harness.PlayerEntityId, new CurrencyComponent(gold: 30, credits: 0));

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Whole)));

        Assert.AreEqual(30, harness.Components.GetPackedPool<CurrencyComponent>().GetReadonly(harness.PileAt(LandingTile)).Gold);
    }

    [TestMethod]
    public void ALitItemPutDownInTheAir_FallsAndStaysLit_EvenDuringTheLockItsOwnUseTook()
    {
        var harness = CreateHarness();
        var idolStackId = InventoryActions.AddItem(harness.Components, harness.PlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 1);
        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Build.Context.Items, harness.PlayerEntityId, idolStackId, out var litStackId));
        ActionLockGate.Lock(harness.ActionLocks, harness.PlayerEntityId, harness.Build.Context.SimulationClock.CurrentFrame, framesToWait: 30);
        var lockBefore = harness.ActionLocks.GetReadonly(harness.PlayerEntityId).UnlockedAtFrame;

        harness.Build.Context.ToggleItemGroundPlacement.PutDownIfGround(harness.PlayerEntityId, litStackId, TestSelections.At(AdjacentTile));

        var stack = harness.StacksOf(harness.PileAt(LandingTile)).Single();
        Assert.IsTrue(stack.Override?.Activator is ToggleItemActivator { IsToggledOn: true });
        Assert.AreEqual(1, harness.Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(harness.PileAt(LandingTile)));
        Assert.AreEqual(lockBefore, harness.ActionLocks.GetReadonly(harness.PlayerEntityId).UnlockedAtFrame, "The use already took its own lock.");
    }

    [TestMethod]
    public void AFlyerKilledInTheAir_FallsStraightDown_HurtingNobody()
    {
        var harness = CreateHarness();
        var goblin = harness.Spawn(Goblin.Id, LandingTile);
        var fairy = harness.Spawn(Fairy.Id, AdjacentTile);
        var goblinHealth = harness.HealthOf(goblin);

        harness.Kill(fairy);

        Assert.AreEqual(LandingTile, harness.PositionOf(fairy));
        Assert.AreEqual(goblinHealth, harness.HealthOf(goblin));
        Assert.IsTrue(harness.Build.World.GetOccupantEntityIdSpanAt(LandingTile).Contains(fairy));
        Assert.IsFalse(harness.Build.World.GetOccupantEntityIdSpanAt(AdjacentTile).Contains(fairy));
    }

    [TestMethod]
    public void AFlyerKilledAboveAWall_FallsOnTheNearestOpenGround()
    {
        var harness = CreateHarness();
        for (var x = LandingTile.X - 1; x <= LandingTile.X + 2; x++)
        {
            for (var y = LandingTile.Y - 2; y <= LandingTile.Y + 2; y++)
            {
                harness.PutWallAt(new Vector3Int(x, y, (int)MapLayer.Ground));
            }
        }

        var fairy = harness.Spawn(Fairy.Id, AdjacentTile);
        harness.Kill(fairy);

        Assert.AreEqual(LandingTile with { X = LandingTile.X - 2 }, harness.PositionOf(fairy));
    }

    [TestMethod]
    public void AFlyerKilledWithNoOpenGroundNear_StaysInTheAir()
    {
        var harness = CreateHarness();
        for (var x = 0; x < 40; x++)
        {
            for (var y = 0; y < 40; y++)
            {
                harness.PutWallAt(new Vector3Int(x, y, (int)MapLayer.Ground));
            }
        }

        var fairy = harness.Spawn(Fairy.Id, AdjacentTile);
        harness.Kill(fairy);

        Assert.AreEqual(AdjacentTile, harness.PositionOf(fairy));
    }

    [TestMethod]
    [DataRow((int)MapLayer.Ground)]
    [DataRow((int)MapLayer.UnderGround)]
    public void ACreatureKilledOnAnotherLayer_StaysWhereItDied(int layer)
    {
        var harness = CreateHarness();
        var tile = AdjacentTile with { Z = layer };
        var goblin = harness.Spawn(Goblin.Id, tile);

        harness.Kill(goblin);

        Assert.AreEqual(tile, harness.PositionOf(goblin));
    }

    [TestMethod]
    public void TheNearestOpenPlace_FitsTheWholeFootprint_WithinTheAreaGiven()
    {
        var harness = CreateHarness();
        var position = LandingTile;
        harness.PutWallAt(position with { X = position.X + 1 });

        Assert.IsTrue(OpenTiles.TryFindNearest(harness.Build.World, position, new Vector2Byte(2, 2), maximumRadius: 3, within: null, out var nearest));
        Assert.AreEqual(position with { X = position.X - 1 }, nearest);

        Assert.IsFalse(OpenTiles.TryFindNearest(harness.Build.World, position, new Vector2Byte(2, 1), maximumRadius: 3, new MapBounds(position.X, position.Y, position.X + 2, position.Y + 1, 3), out _));
    }

    [TestMethod]
    public void AFreeGroundCell_IsTheOneNearestInAStraightLine_ClearOfWallsAndCreatures()
    {
        var harness = CreateHarness();
        var origin = LandingTile;
        harness.PutWallAt(origin);
        harness.PutWallAt(origin with { Y = origin.Y - 1 });
        harness.Spawn(Goblin.Id, origin with { X = origin.X - 1 });

        var nearest = Game.Floors.FloorBuilder.FindFreeGroundCellNear(harness.Build.World, origin);

        Assert.AreEqual(1, System.Math.Abs(nearest.X - origin.X) + System.Math.Abs(nearest.Y - origin.Y), "A side neighbour before a corner.");
        Assert.AreEqual(-1, harness.Build.World.GetEntityIdAt(nearest));
        Assert.IsFalse(harness.Build.World.IsCellBlocked(nearest));
    }

    [TestMethod]
    public void SeveralStacksDroppedTogether_AreOnePileOneHitAndOneLock()
    {
        var harness = CreateHarness();
        var dummy = harness.Spawn(TestDummyBlueprint.Id, LandingTile);
        var healthBefore = harness.HealthOf(dummy);
        var stackIds = new ItemStackInstanceIds([harness.GiveItem(quantity: 3), harness.GiveItem(quantity: 1), harness.GiveItem(quantity: 2)]);

        Assert.AreEqual(ItemDropRefusal.None, harness.Drop(ItemDrop.OfStacks(stackIds, TransferAmount.Whole)));

        Assert.HasCount(3, harness.StacksOf(harness.PileAt(LandingTile)));
        Assert.AreEqual(FallingDrops.Damage, healthBefore - harness.HealthOf(dummy), 0.01f);
        Assert.IsTrue(harness.IsPlayerLocked);
        Assert.IsEmpty(harness.StacksOf(harness.PlayerEntityId));
    }
}
