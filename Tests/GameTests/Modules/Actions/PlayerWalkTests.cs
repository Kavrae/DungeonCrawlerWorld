using Engine.ECS.Systems;
using Engine.Math;
using Engine.Settings;
using Game.Blueprints.Objects;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

[TestClass]
public sealed class PlayerWalkTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int MaximumFrames = 3_000;

    private static Vector3Int Tile(int x, int y) => new(x, y, Ground);

    [TestMethod]
    public void MoveTo_WalksTheWholeWay_ThenClearsTheDestination()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(20, 14)));
        Assert.AreEqual(Tile(20, 14), scene.TargetMapPosition);
        scene.RunUntilStopped();

        Assert.AreEqual(Tile(20, 14), scene.PlayerPosition);
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Arrived }, scene.Stops);
        Assert.IsNull(scene.TargetMapPosition);
    }

    [TestMethod]
    public void ALargePlayer_StopsOnceItsFootprintCoversTheTile()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), playerSide: 3);

        scene.Commands.MoveTo(Tile(20, 14));
        scene.RunUntilStopped();

        Assert.AreEqual(Tile(18, 12), scene.PlayerPosition);
        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
    }

    [TestMethod]
    public void MoveTo_AroundAWallBuiltAcrossThePath_StillArrives()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();

        for (var y = 0; y < 18; y++)
        {
            scene.Wall(12, y);
        }

        scene.RunUntilStopped();

        Assert.AreEqual(Tile(20, 10), scene.PlayerPosition);
        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
    }

    [TestMethod]
    public void SeveralWallsAtOnce_CostOneSearchBeforeTheNextStep()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Commands.MoveTo(Tile(30, 10));
        scene.RunUntilMoved();
        var searchesBefore = scene.Walk.SearchCount;

        scene.Wall(14, 10);
        scene.Wall(18, 10);
        scene.Wall(22, 9);
        scene.Wall(22, 10);
        scene.Wall(22, 11);
        scene.RunUntilMoved();

        Assert.AreEqual(searchesBefore + 1, scene.Walk.SearchCount);
    }

    [TestMethod]
    public void AWallNothingChangedTheWayTo_NeedsNoSearch()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Commands.MoveTo(Tile(30, 10));
        scene.RunUntilMoved();
        var searchesBefore = scene.Walk.SearchCount;

        scene.Wall(20, 2);
        scene.RunUntilMoved();

        Assert.AreEqual(searchesBefore, scene.Walk.SearchCount);
    }

    [TestMethod]
    public void SomethingStandingInTheWay_IsWalkedAround()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(12, 10));
        scene.RunUntilMoved();
        var chest = scene.Chest(7, 10);
        Assert.IsTrue(scene.World.IsBlocking(chest));

        scene.RunUntilStopped();

        Assert.AreEqual(Tile(12, 10), scene.PlayerPosition);
        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
    }

    [TestMethod]
    public void SomethingThatCouldMoveBlockingTheOnlyWay_StopsTheWalkAfterTheWait()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        for (var x = 0; x < 48; x++)
        {
            if (x != 8)
            {
                scene.Wall(x, 9);
                scene.Wall(x, 11);
            }
        }

        scene.Wall(3, 10);
        scene.Commands.MoveTo(Tile(16, 10));
        scene.RunUntilMoved();
        var blocker = scene.Chest(8, 10);
        scene.Session.EcsContext.ComponentManager.GetPackedPool<MovementComponent>().Add(blocker, new MovementComponent(null, null));
        scene.Wall(8, 9);
        scene.Wall(8, 11);

        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Blocked, scene.Stops.Single());
        Assert.IsLessThan(8, scene.PlayerPosition.X);
    }

    [TestMethod]
    public void AWallInTheDark_IsLearnedWhenBumpedInto_AndWalkedAround()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        for (var y = 0; y < 18; y++)
        {
            scene.Wall(12, y);
        }

        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilStopped();

        Assert.AreEqual(Tile(20, 10), scene.PlayerPosition);
    }

    [TestMethod]
    public void AWasdPress_EndsTheWalk()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));

        scene.Commands.QueueMove(new Vector3Int(0, 1, 0));

        Assert.IsFalse(scene.Walk.IsWalking);
        Assert.AreEqual(PlayerWalkStop.Replaced, scene.Stops.Single());
        Assert.IsNull(scene.TargetMapPosition);
    }

    private static bool Use(PlayerSessionScene scene, Guid actionId, Vector3Int aim) =>
        scene.Commands.QueueAction(actionId, scene.Session.Views.TargetingView.Select(
            scene.PlayerEntityId, TestContent.Action(actionId).Activator, TargetingMode.Ground, aim, scene.Session.SimulationClock.CurrentFrame));

    private static uint GivePotion(PlayerSessionScene scene, ActionTiming timing)
    {
        var potion = TestContent.Item(BuiltInItemIds.HealthPotion);
        return InventoryActions.AddItemWithOverride(
            scene.Session.EcsContext.ComponentManager, scene.PlayerEntityId, potion with { Activator = (PotionActivator)potion.Activator! with { Timing = timing } }, quantity: 5);
    }

    private static bool Drink(PlayerSessionScene scene, uint stackInstanceId) =>
        scene.Commands.QueueItemActivation(stackInstanceId, TargetSelection.Ground(scene.PlayerPosition));

    /// <summary>Every use the player makes, with the frame and tile it went on.</summary>
    private static List<(long Frame, Vector3Int Tile)> RecordUses(PlayerSessionScene scene)
    {
        var uses = new List<(long, Vector3Int)>();
        scene.Session.EcsContext.EventBus.Subscribe<ActivationUsedEvent>(used =>
        {
            if (used.EntityId == scene.PlayerEntityId)
            {
                uses.Add((scene.Frame, scene.PlayerPosition));
            }
        });
        return uses;
    }

    private static int FramesUntilStepEnds(PlayerSessionScene scene) =>
        MovementCooldown.FramesRemaining(scene.Session.EcsContext.ComponentManager.GetPackedPool<MovementComponent>(), scene.PlayerEntityId, scene.Frame);

    [TestMethod]
    [DataRow(ActionTimingCategory.Immediate, false)]
    [DataRow(ActionTimingCategory.Immediate, true)]
    [DataRow(ActionTimingCategory.Delayed, false)]
    [DataRow(ActionTimingCategory.Delayed, true)]
    [DataRow(ActionTimingCategory.FreeCast, false)]
    [DataRow(ActionTimingCategory.FreeCast, true)]
    public void AUseMidStep_FiresFromTheTileSteppedTo_AndTheWalkReachesWhereItWasGoing(ActionTimingCategory category, bool usesItem)
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        var uses = RecordUses(scene);
        var potion = GivePotion(scene, new ActionTiming(category, ActionLockFrames: category == ActionTimingCategory.Delayed ? (ushort)40 : null));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();
        scene.RunFrames(4);
        var tile = scene.PlayerPosition;
        var stepEndsAtFrame = scene.Frame + FramesUntilStepEnds(scene);
        var pressedAtFrame = scene.Frame;
        var actionId = category switch
        {
            ActionTimingCategory.Immediate => BuiltInActionIds.QuickAttack,
            ActionTimingCategory.Delayed => BuiltInActionIds.PowerAttack,
            _ => BuiltInActionIds.BattleFury,
        };
        var delayFrames = category != ActionTimingCategory.Delayed ? 0 : usesItem ? 40 : 60;

        Assert.IsTrue(usesItem ? Drink(scene, potion) : Use(scene, actionId, tile + new Vector3Int(1, 0, 0)));
        while (uses.Count == 0)
        {
            Assert.IsLessThan(pressedAtFrame + 200, scene.Frame, "It never fired.");
            scene.RunFrame();
        }

        Assert.AreEqual(tile, uses[0].Tile);
        Assert.AreEqual(pressedAtFrame + 1 + delayFrames, uses[0].Frame);
        Assert.IsTrue(scene.Walk.IsWalking);
        var wentAtFrame = scene.Frame;
        scene.RunUntilMoved();
        Assert.AreEqual(category == ActionTimingCategory.Delayed ? wentAtFrame + 1 : stepEndsAtFrame, scene.Frame, "The next step waits only for its own cooldown and a windup.");

        scene.RunUntilStopped();
        Assert.AreEqual(Tile(20, 10), scene.PlayerPosition);
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Arrived }, scene.Stops);
    }

    [TestMethod]
    public void FreeCastUsesAndToggles_NeverChangeTheFrameOfAStep()
    {
        List<(long, Vector3Int)> StepsOf(bool usesThings)
        {
            var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
            var uses = RecordUses(scene);
            var potion = GivePotion(scene, new ActionTiming(ActionTimingCategory.FreeCast));
            var steps = new List<(long, Vector3Int)>();
            scene.Commands.MoveTo(Tile(24, 14));
            while (scene.Walk.IsWalking)
            {
                Assert.IsLessThan(MaximumFrames, scene.Frame);
                if (usesThings)
                {
                    _ = (scene.Frame % 3) switch
                    {
                        0 => Use(scene, BuiltInActionIds.Lantern, scene.PlayerPosition),
                        1 => Use(scene, BuiltInActionIds.BattleFury, scene.PlayerPosition),
                        _ => Drink(scene, potion),
                    };
                }

                var before = scene.PlayerPosition;
                scene.RunFrame();
                if (scene.PlayerPosition != before)
                {
                    steps.Add((scene.Frame, scene.PlayerPosition));
                }
            }

            Assert.AreEqual(usesThings, uses.Count > 5, $"{uses.Count} uses.");
            return steps;
        }

        CollectionAssert.AreEqual(StepsOf(usesThings: false), StepsOf(usesThings: true));
    }

    [TestMethod]
    public void AUseWaitingForTheLock_LetsStepsGoOn_AndGoesTheFrameItEnds()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        var uses = RecordUses(scene);
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();
        var locks = scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>();
        var stepEndsAtFrame = scene.Frame + FramesUntilStepEnds(scene);
        scene.RunFrames(FramesUntilStepEnds(scene) - 5);
        ActionLockGate.Lock(locks, scene.PlayerEntityId, scene.Frame, framesToWait: 10);
        var lockEndsAtFrame = scene.Frame + 10;

        Assert.IsTrue(Use(scene, BuiltInActionIds.QuickAttack, scene.PlayerPosition));
        scene.RunUntilMoved();
        Assert.AreEqual(stepEndsAtFrame, scene.Frame, "The lock holds no step back.");
        Assert.IsEmpty(uses);
        while (uses.Count == 0)
        {
            Assert.IsLessThanOrEqualTo(lockEndsAtFrame, scene.Frame);
            scene.RunFrame();
        }

        Assert.AreEqual(lockEndsAtFrame, uses[0].Frame);
    }

    [TestMethod]
    public void AUseWaitingForTheLock_WalkedOutOfReachOfItsAim_IsRefusedAndSpendsNothing()
    {
        var scene = new PlayerSessionScene(Tile(10, 10), isLit: true);
        var uses = RecordUses(scene);
        var potion = GivePotion(scene, new ActionTiming(ActionTimingCategory.Immediate));
        var spec = TestContent.Item(BuiltInItemIds.HealthPotion).Activator!.Targeting;
        var refused = new List<Vector3Int>();
        scene.Commands.WaitingUseRefused += refused.Add;
        var componentManager = scene.Session.EcsContext.ComponentManager;
        scene.Commands.MoveTo(Tile(26, 10));
        scene.RunUntilMoved();
        scene.RunFrames(FramesUntilStepEnds(scene) - 5);
        ActionLockGate.Lock(componentManager.GetPackedPool<ActionLockComponent>(), scene.PlayerEntityId, scene.Frame, framesToWait: 10);
        var aimedTile = scene.PlayerPosition - new Vector3Int(spec.MaximumRange, 0, 0);

        Assert.IsTrue(scene.Commands.QueueItemActivation(potion, TargetSelection.Ground(aimedTile, spec)));
        scene.RunUntilStopped();

        CollectionAssert.AreEqual(new[] { aimedTile }, refused);
        Assert.IsEmpty(uses);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<Game.Modules.Inventory.Components.InventoryItemStackComponent>(), scene.PlayerEntityId, potion, out var stack));
        Assert.AreEqual(5, (int)stack.Quantity);
        Assert.AreEqual(Tile(26, 10), scene.PlayerPosition);
    }

    [TestMethod]
    public void AUsePressedAfterTheNextStepWasWritten_GoesFirst_AndCostsTheWalkNoSearch()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        var uses = RecordUses(scene);
        scene.Commands.MoveTo(Tile(20, 14));
        scene.RunUntilMoved();
        scene.RunFrames(FramesUntilStepEnds(scene) - 1);
        var tile = scene.PlayerPosition;
        var searches = scene.Walk.SearchCount;
        var stepsAhead = scene.Walk.StepsAhead.ToArray();

        scene.Commands.Flush(default);
        Assert.HasCount(stepsAhead.Length - 1, scene.Walk.StepsAhead.ToArray(), "Precondition: the next step was written.");
        Assert.IsTrue(Use(scene, BuiltInActionIds.QuickAttack, tile));
        CollectionAssert.AreEqual(stepsAhead, scene.Walk.StepsAhead.ToArray());

        scene.RunFrame();
        Assert.AreEqual(tile, uses.Single().Tile);
        scene.RunUntilStopped();
        Assert.AreEqual(Tile(20, 14), scene.PlayerPosition);
        Assert.AreEqual(searches, scene.Walk.SearchCount);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "To a tile")]
    [DataRow(true, DisplayName = "To a chest")]
    public void ADodge_MovesThePlayerAtOnce_AndTheWalkGoesOnByANewPath(bool toChest)
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        var chest = scene.Chest(20, 10);
        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.None, toChest ? scene.Commands.MoveToEntity(chest) : scene.Commands.MoveTo(Tile(20, 14)));
        scene.RunUntilMoved();
        scene.RunFrames(4);
        var tile = scene.PlayerPosition;
        var searches = scene.Walk.SearchCount;

        Assert.IsTrue(scene.Commands.QueueAction(BuiltInActionIds.Dodge, TargetSelection.Ground(tile), stepDirectionOnActivation: new Vector3Int(0, -1, 0)));
        scene.RunFrames(2);
        Assert.AreEqual(tile + new Vector3Int(0, -1, 0), scene.PlayerPosition);
        Assert.IsTrue(scene.Walk.IsWalking);

        scene.RunUntilMoved();
        Assert.AreEqual(searches + 1, scene.Walk.SearchCount);
        scene.RunUntilStopped();
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Arrived }, scene.Stops);
        if (!toChest)
        {
            Assert.AreEqual(Tile(20, 14), scene.PlayerPosition);
        }
    }

    [TestMethod]
    public void CancellingAWindup_LetsTheWalkGoOn_AndStoppingAfterThatEndsIt()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();
        Assert.IsTrue(Use(scene, BuiltInActionIds.PowerAttack, scene.PlayerPosition));
        var windups = scene.Session.EcsContext.ComponentManager.GetPackedPool<PendingWindupComponent>();
        while (!windups.Has(scene.PlayerEntityId))
        {
            Assert.IsLessThan(200, scene.Frame, "The windup never started.");
            scene.RunFrame();
        }

        scene.RunFrames(5);
        var tile = scene.PlayerPosition;
        var stepEndsAtFrame = scene.Frame + FramesUntilStepEnds(scene);
        Assert.IsTrue(scene.Commands.TryCancelWindup(scene.Frame));
        Assert.IsTrue(scene.Walk.IsWalking);
        scene.RunUntilMoved();
        Assert.AreEqual(stepEndsAtFrame, scene.Frame, "Cancelling freed the movement the windup held, but not the step's own cooldown.");

        tile = scene.PlayerPosition;
        Assert.IsTrue(scene.Commands.StopWalking());
        scene.RunFrames(60);
        Assert.AreEqual(tile, scene.PlayerPosition);
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Stopped }, scene.Stops);
    }

    [TestMethod]
    public void AWalkIntoRange_WaitsWhereItStops_ForTheActionLock()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Chest(8, 10);
        scene.RunFrames(2);
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.Adjacent, MaximumRange: 0, Anchor: Engine.Tiles.TargetAnchor.Caster);
        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(Tile(8, 10), spec)));
        var locks = scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>();
        const int LockFrames = 300;
        var lockEndsAtFrame = scene.Frame + LockFrames;
        ActionLockGate.Lock(locks, scene.PlayerEntityId, scene.Frame, LockFrames);

        while (scene.Frame < lockEndsAtFrame - 1)
        {
            scene.RunFrame();
            Assert.IsTrue(scene.Walk.IsWalking, $"Frame {scene.Frame}");
        }

        Assert.AreEqual(7, scene.PlayerPosition.X, "It walked there without waiting for the lock.");
        scene.RunFrame();
        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
    }

    [TestMethod]
    public void StopWalking_EndsTheWalk_AndSaysWhetherThereWasOne()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));

        Assert.IsTrue(scene.Commands.StopWalking());
        Assert.IsFalse(scene.Commands.StopWalking());
        Assert.AreEqual(PlayerWalkStop.Stopped, scene.Stops.Single());
    }

    [TestMethod]
    public void AStagger_OnlyPausesTheWalk()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();

        scene.Session.EcsContext.EventBus.Publish(new EntityInterruptedEvent(scene.PlayerEntityId, ActionSource.Admin, InterruptionCause.Stagger));

        Assert.IsTrue(scene.Walk.IsWalking);
        scene.RunUntilStopped();
        Assert.AreEqual(Tile(20, 10), scene.PlayerPosition);
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Arrived }, scene.Stops);
    }

    [TestMethod]
    public void ATeleport_StopsTheWalk()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();

        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(scene.PlayerEntityId, Tile(10, 18)));

        Assert.IsFalse(scene.Walk.IsWalking);
        CollectionAssert.AreEqual(new[] { PlayerWalkStop.Stopped }, scene.Stops);
        Assert.IsNull(scene.TargetMapPosition);
    }

    [TestMethod]
    public void MoveTo_DuringAWindup_IsRefused_AndStartsNothing()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Session.EcsContext.ComponentManager.GetPackedPool<PendingWindupComponent>().Add(scene.PlayerEntityId, PendingWindupComponent.ForAction(
            TestContent.Action(BuiltInActionIds.MagicMissile), TargetSelection.Ground(Tile(8, 10)), readyAtFrame: 10_000));

        Assert.AreEqual(PlayerWalkRefusal.DuringWindup, scene.Commands.MoveTo(Tile(20, 10)));
        Assert.IsFalse(scene.Walk.IsWalking);
        Assert.IsNull(scene.TargetMapPosition);
    }

    [TestMethod]
    public void AWayIntoRangeTooFarForTheFirstSearch_IsFoundByTheWiderSecondSearch()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true, mapWidth: 64);
        for (var x = 0; x <= 4 + PlayerWalk.SearchMargin + 2; x++)
        {
            scene.Wall(x, 12);
        }

        scene.RunFrames(2);
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.SingleTarget, MaximumRange: 1, AimLineOfSight: Engine.Tiles.LineOfSightRule.Required);
        var aimedTile = Tile(4, 16);

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(aimedTile, spec)));
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
        Assert.IsTrue(Engine.Tiles.AimRule.IsAllowedFrom(spec.AimRanges, spec.AimLineOfSight, scene.PlayerPosition, new Vector2Byte(1, 1), aimedTile, scene.World));
    }

    [TestMethod]
    public void AWalkToAWall_SearchesOnce_AndWalksAsNearAsItGets()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Wall(12, 10);
        scene.RunFrames(2);
        var searchesBefore = scene.Walk.SearchCount;

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(12, 10)));

        Assert.AreEqual(searchesBefore + 1, scene.Walk.SearchCount, "No wide second try for a tile that can't be reached.");
    }

    [TestMethod]
    public void MoveTo_WhereNoTileIsNearer_IsRefused_AndStartsNothing()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        for (var y = 9; y <= 11; y++)
        {
            for (var x = 3; x <= 5; x++)
            {
                if (x != 4 || y != 10)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.RunFrames(2);

        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));
        Assert.IsFalse(scene.Walk.IsWalking);
    }

    [TestMethod]
    public void ARefusedWalk_IsSearchedAgain_OnceAWallAroundThePlayerIsGone()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        for (var y = 9; y <= 11; y++)
        {
            for (var x = 3; x <= 5; x++)
            {
                if (x != 4 || y != 10)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));

        scene.World.SetStructure(Tile(4, 9), new TerrainCell(TerrainRegistry.None));

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(4, 2)), "The same ask from the same tile is searched again once the walls changed.");
        Assert.IsTrue(scene.Walk.IsWalking);
    }

    /// <summary>Walls all round the player but one gap, held by a chest: a fixture, which a path treats as a wall.</summary>
    private static int BoxInWithAChestInTheGap(PlayerSessionScene scene)
    {
        for (var y = 9; y <= 11; y++)
        {
            for (var x = 3; x <= 5; x++)
            {
                if ((x != 4 || y != 10) && (x != 4 || y != 9))
                {
                    scene.Wall(x, y);
                }
            }
        }

        return scene.Chest(4, 9);
    }

    [TestMethod]
    public void AForceMoveOntoATileKnownToBeBlocked_IsRefused_ThoughAPlainWalkGoesAsNearAsItCan()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Wall(10, 10);
        scene.Chest(10, 14);
        var definitions = scene.Session.Catalogs.Definitions;
        scene.Session.Internals.Factory.LoadContentFor(definitions.GetId(Game.Blueprints.Objects.GeneralShop.Id));
        scene.Session.Internals.Factory.Spawn(SpawnRequest.At(definitions.GetId(Game.Blueprints.Objects.GeneralShop.Id), Tile(14, 14)));
        scene.RunFrames(2);

        foreach (var blocked in new[] { Tile(10, 10), Tile(10, 14), Tile(14, 14), Tile(-1, 10) })
        {
            Assert.IsTrue(scene.Walk.IsKnownBlockedAt(blocked), $"{blocked}");
            Assert.AreEqual(PlayerWalkRefusal.TileBlocked, scene.Commands.MoveTo(blocked, isForceMove: true), $"{blocked}");
            Assert.IsFalse(scene.Walk.IsWalking);
        }

        Assert.IsFalse(scene.Walk.IsKnownBlockedAt(Tile(12, 10)));
        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(10, 10)));
    }

    [TestMethod]
    public void AHeldForceMoveOverABlockedTile_IsRefused_AndTheWalkKeepsItsDestination()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Wall(10, 14);
        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(12, 10), isForceMove: true));

        scene.Commands.HoldWalkTo(Tile(10, 14), isForceMove: true);

        Assert.IsTrue(scene.Walk.IsWalking);
        Assert.AreEqual(Tile(12, 10), scene.TargetMapPosition);

        scene.Commands.HoldWalkTo(Tile(10, 14), isForceMove: false);
        Assert.AreEqual(Tile(10, 14), scene.TargetMapPosition, "A plain held walk goes as near as it can.");
    }

    [TestMethod]
    public void WhetherATileIsKnownBlocked_IsAskedOnThePlayersLayer()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Wall(10, 10);
        scene.RunFrames(2);

        for (var layer = 0; layer < 3; layer++)
        {
            Assert.IsTrue(scene.Walk.IsKnownBlockedAt(Tile(10, 10) with { Z = layer }), $"Layer {layer}");
            Assert.IsFalse(scene.Walk.IsKnownBlockedAt(Tile(12, 10) with { Z = layer }), $"Layer {layer}");
        }
    }

    [TestMethod]
    public void AForceMoveOntoAWallThePlayerHasNotSeen_IsNotRefused()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Wall(20, 10);
        scene.RunFrames(2);

        Assert.IsFalse(scene.Walk.IsKnownBlockedAt(Tile(20, 10)), "Refusing it would give the wall away.");
        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(20, 10), isForceMove: true));
    }

    [TestMethod]
    public void ARefusedWalk_IsSearchedAgain_OnceTheFixtureInTheWayIsGone()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        var chest = BoxInWithAChestInTheGap(scene);
        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));

        scene.Session.EcsContext.EntityManager.DestroyEntity(chest);

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(4, 2)), "The same ask from the same tile is searched again once a fixture has gone.");
        Assert.IsTrue(scene.Walk.IsWalking);
    }

    [TestMethod]
    public void ARefusedWalk_IsNotSearchedAgain_ForAFixtureInANeighborhoodItsSearchNeverReaches()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), mapWidth: 2048);
        BoxInWithAChestInTheGap(scene);
        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));
        var searchesAfterTheRefusal = scene.Walk.SearchCount;

        var farChest = scene.Chest(1500, 12);
        scene.Session.EcsContext.EntityManager.DestroyEntity(farChest);

        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));
        Assert.AreEqual(searchesAfterTheRefusal, scene.Walk.SearchCount, "Only the neighborhoods a search covers can change what it finds.");
    }

    [TestMethod]
    public void ARefusedWalk_IsNotSearchedAgain_ForACreatureComingOrGoing()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        BoxInWithAChestInTheGap(scene);
        scene.RunFrames(2);
        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));
        var searchesAfterTheRefusal = scene.Walk.SearchCount;
        var definitions = scene.Session.Catalogs.Definitions;
        scene.Session.Internals.Factory.LoadContentFor(definitions.GetId(GoblinForeman.Id));

        var creature = scene.Session.Internals.Factory.Spawn(SpawnRequest.At(definitions.GetId(GoblinForeman.Id), Tile(30, 12)));
        scene.Session.EcsContext.EntityManager.DestroyEntity(creature);

        Assert.AreEqual(PlayerWalkRefusal.NoWayCloser, scene.Commands.MoveTo(Tile(4, 2)));
        Assert.AreEqual(searchesAfterTheRefusal, scene.Walk.SearchCount, "Creatures are never path walls: one spawning or dying leaves a refusal standing.");
    }

    [TestMethod]
    public void HoldWalkTo_PointsTheWalkAtTheCursor_SearchingOnlyAtTheNextStep()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();
        var searchesBefore = scene.Walk.SearchCount;

        for (var frame = 0; frame < 10; frame++)
        {
            scene.Commands.HoldWalkTo(Tile(20, 14), isForceMove: false);
        }

        Assert.IsLessThanOrEqualTo(searchesBefore + 1, scene.Walk.SearchCount, "Holding the cursor still costs at most the one search the changed tile asks for.");
        Assert.AreEqual(Tile(20, 14), scene.TargetMapPosition);
        scene.RunUntilStopped();

        Assert.AreEqual(Tile(20, 14), scene.PlayerPosition);
        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
    }

    [TestMethod]
    public void HoldWalkTo_OverThePlayer_StopsTheWalk()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();

        scene.Commands.HoldWalkTo(scene.PlayerPosition, isForceMove: false);

        Assert.IsFalse(scene.Walk.IsWalking);
        Assert.IsNull(scene.TargetMapPosition);
    }

    [TestMethod]
    public void ForceMove_WalksStraightOverLava_ThatAPlainWalkGoesAround()
    {
        var lavaTiles = new HashSet<Vector3Int>();
        void LayLava(PlayerSessionScene scene)
        {
            var lava = new TerrainCell(scene.World.Terrain.GetId(BuiltInTerrainIds.Lava));
            for (var y = 6; y <= 14; y++)
            {
                scene.World.SetTerrain(12, y, TerrainLayer.Ground, lava);
                lavaTiles.Add(Tile(12, y));
            }

            scene.RunFrames(2);
        }

        bool CrossesLava(PlayerSessionScene scene)
        {
            var crossed = false;
            for (var frame = 0; frame < MaximumFrames && scene.Walk.IsWalking; frame++)
            {
                scene.RunFrame();
                crossed |= lavaTiles.Contains(scene.PlayerPosition);
            }

            return crossed;
        }

        var plain = new PlayerSessionScene(Tile(4, 10), isLit: true);
        LayLava(plain);
        plain.Commands.MoveTo(Tile(20, 10));
        Assert.IsFalse(CrossesLava(plain), "A plain walk pays for lava and goes around it.");

        var forced = new PlayerSessionScene(Tile(4, 10), isLit: true);
        LayLava(forced);
        forced.Commands.MoveTo(Tile(20, 10), isForceMove: true);
        Assert.IsTrue(CrossesLava(forced), "Force Move pays nothing and goes straight.");
    }

    [TestMethod]
    public void AForcedWalkIntoRange_WalksStraightOverLava_ThatAPlainOneGoesAround_ThenStopsWhereTheAimIsAllowed()
    {
        var lavaTiles = new HashSet<Vector3Int>();
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.SingleTarget, MaximumRange: 2, AimLineOfSight: Engine.Tiles.LineOfSightRule.Required);
        var aimedTile = Tile(20, 10);

        PlayerSessionScene Walk(bool isForceMove)
        {
            var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
            var lava = new TerrainCell(scene.World.Terrain.GetId(BuiltInTerrainIds.Lava));
            for (var y = 6; y <= 14; y++)
            {
                scene.World.SetTerrain(12, y, TerrainLayer.Ground, lava);
                lavaTiles.Add(Tile(12, y));
            }

            scene.RunFrames(2);
            Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(aimedTile, spec), isForceMove: isForceMove));
            return scene;
        }

        bool CrossesLavaThenArrives(PlayerSessionScene scene)
        {
            var crossed = false;
            for (var frame = 0; frame < MaximumFrames && scene.Walk.IsWalking; frame++)
            {
                scene.RunFrame();
                crossed |= lavaTiles.Contains(scene.PlayerPosition);
            }

            Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
            Assert.IsTrue(Engine.Tiles.AimRule.IsAllowedFrom(spec.AimRanges, spec.AimLineOfSight, scene.PlayerPosition, new Vector2Byte(1, 1), aimedTile, scene.World), "It stops where the confirm is allowed.");
            return crossed;
        }

        Assert.IsFalse(CrossesLavaThenArrives(Walk(isForceMove: false)), "A plain walk into range pays for lava and goes around it.");
        Assert.IsTrue(CrossesLavaThenArrives(Walk(isForceMove: true)), "A forced walk into range pays nothing and goes straight.");
    }

    [TestMethod]
    public void MoveToEntity_StopsTouchingIt_AndFollowsItWhenItMoves()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        var chest = scene.Chest(20, 10);
        scene.RunFrames(2);

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToEntity(chest));
        scene.RunUntilMoved();
        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(chest, Tile(20, 18)));
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
        var chestPosition = scene.Session.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(chest).Position;
        Assert.AreEqual(Tile(20, 18), chestPosition);
        Assert.IsLessThanOrEqualTo(1, Math.Max(Math.Abs(scene.PlayerPosition.X - chestPosition.X), Math.Abs(scene.PlayerPosition.Y - chestPosition.Y)), "The footprints touch.");
    }

    [TestMethod]
    public void MoveToEntity_WhenItIsDestroyed_StopsAsTargetGone()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        var chest = scene.Chest(20, 10);
        scene.RunFrames(2);
        scene.Commands.MoveToEntity(chest);
        scene.RunUntilMoved();

        scene.Session.EcsContext.EntityManager.DestroyEntity(chest);
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.TargetGone, scene.Stops.Last());
    }

    [TestMethod]
    public void MoveToUse_ARangedAim_StopsAtItsRange_InSight_NeverInMelee()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        for (var y = 4; y <= 16; y++)
        {
            scene.Wall(16, y);
        }

        scene.RunFrames(2);
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.SingleTarget, MaximumRange: 5, AimLineOfSight: Engine.Tiles.LineOfSightRule.Required);
        var aimedTile = Tile(24, 10);

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(aimedTile, spec)));
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
        Assert.IsTrue(Engine.Tiles.AimRule.IsAllowedFrom(spec.AimRanges, spec.AimLineOfSight, scene.PlayerPosition, new Vector2Byte(1, 1), aimedTile, scene.World), "It stops where the confirm is allowed.");
        Assert.IsGreaterThan(1, Math.Max(Math.Abs(scene.PlayerPosition.X - aimedTile.X), Math.Abs(scene.PlayerPosition.Y - aimedTile.Y)), "A ranged aim never walks into melee.");
    }

    [TestMethod]
    public void MoveToUse_WhereNoPlaceAllowsTheAim_IsRefused_AndWalksNowhere()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        for (var y = 7; y <= 13; y++)
        {
            for (var x = 21; x <= 27; x++)
            {
                if (x == 21 || x == 27 || y == 7 || y == 13)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.RunFrames(2);
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.SingleTarget, MaximumRange: 2, AimLineOfSight: Engine.Tiles.LineOfSightRule.Required);

        Assert.AreEqual(PlayerWalkRefusal.OutOfReach, scene.Commands.MoveToUse(spec, TargetSelection.Ground(Tile(24, 10), spec)));
        Assert.IsFalse(scene.Walk.IsWalking);
        Assert.IsNull(scene.TargetMapPosition);
    }

    [TestMethod]
    public void ALargePlayer_NeverPathsThroughAGapNarrowerThanItself()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), playerSide: 3, isLit: true);
        for (var y = 0; y < 24; y++)
        {
            if (y != 11)
            {
                scene.Wall(20, y);
            }
        }

        scene.RunFrames(2);
        scene.Commands.MoveTo(Tile(30, 11));
        Assert.IsTrue(scene.Walk.IsWalking);
        foreach (var step in scene.Walk.StepsAhead)
        {
            Assert.IsLessThan(18, step.X, $"A 3x3 footprint at {step} covers the wall's column.");
        }

        scene.RunUntilStopped();
        Assert.AreEqual(PlayerWalkStop.ArrivedShort, scene.Stops.Last());
        Assert.AreEqual(18, scene.PlayerPosition.X + 1, "It stops against the wall, as near as a 3x3 footprint gets.");
    }

    [TestMethod]
    public void ABlockingEntityThatCannotMove_IsAWallToTheSearch()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        for (var y = 0; y < 24; y++)
        {
            if (y != 10 && y != 3)
            {
                scene.Wall(20, y);
            }
        }

        var chest = scene.Chest(20, 10);
        scene.RunFrames(2);

        scene.Commands.MoveTo(Tile(30, 10));

        Assert.IsTrue(scene.Session.World.IsBlocking(chest));
        CollectionAssert.DoesNotContain(scene.Walk.StepsAhead.ToArray(), Tile(20, 10), "The path goes through the gap at y 3, never through the chest.");
        var searches = scene.Walk.SearchCount;
        scene.RunUntilStopped();
        Assert.AreEqual(Tile(30, 10), scene.PlayerPosition);
        Assert.AreEqual(searches, scene.Walk.SearchCount, "Nothing on the way was met, so nothing was searched again.");
    }

    [TestMethod]
    public void AWalkToAnEntity_EndsTheMomentItTouches_WithoutWaitingForTheLastStepsCooldown()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        var chest = scene.Chest(12, 10);
        scene.RunFrames(2);
        var movements = scene.Session.EcsContext.ComponentManager.GetPackedPool<MovementComponent>();
        var wasSteppingOnArrival = false;
        scene.Walk.Stopped += reason => wasSteppingOnArrival = reason == PlayerWalkStop.Arrived && MovementCooldown.FramesRemaining(movements, scene.PlayerEntityId, scene.Session.SimulationClock.CurrentFrame) > 0;

        scene.Commands.MoveToEntity(chest);
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
        Assert.IsTrue(wasSteppingOnArrival, "The last step's cooldown is still running when the walk arrives.");
    }

    [TestMethod]
    public void ALargePlayer_ClickingInsideARoomWithANarrowDoor_NeverPlansAFootprintOnAWall()
    {
        var scene = new PlayerSessionScene(Tile(8, 4), playerSide: 3, isLit: true);
        string[] room =
        [
            "##########",
            "#........#",
            "#........#",
            ".........#",
            "#........#",
            "#........#",
            "##########",
        ];
        for (var row = 0; row < room.Length; row++)
        {
            for (var column = 0; column < room[row].Length; column++)
            {
                if (room[row][column] == '#')
                {
                    scene.Wall(30 + column, 10 + row);
                }
            }
        }

        scene.RunFrames(2);
        scene.Commands.MoveTo(Tile(35, 13));

        void AssertNoWallUnder(Vector3Int origin)
        {
            for (var y = origin.Y; y < origin.Y + 3; y++)
            {
                for (var x = origin.X; x < origin.X + 3; x++)
                {
                    Assert.IsFalse(scene.World.IsCellBlocked(Tile(x, y)), $"The footprint at {origin} covers the wall at ({x}, {y}).");
                }
            }
        }

        foreach (var step in scene.Walk.StepsAhead)
        {
            AssertNoWallUnder(step);
        }

        AssertNoWallUnder(scene.Walk.End.Origin);
        scene.RunUntilStopped();
        AssertNoWallUnder(scene.PlayerPosition);
    }

    [TestMethod]
    public void AWalkIntoRange_ArrivesTheFrameItsTileIsReached_NotWhenTheStepEnds()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        scene.Chest(8, 10);
        scene.RunFrames(60);
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.Adjacent, MaximumRange: 0, Anchor: Engine.Tiles.TargetAnchor.Caster);
        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(Tile(8, 10), spec)));
        while (scene.PlayerPosition.X < 7)
        {
            Assert.IsLessThan(MaximumFrames, scene.Frame);
            scene.RunFrame();
        }

        Assert.IsGreaterThan(5, FramesUntilStepEnds(scene), "Precondition: the last step is still under way.");
        scene.RunFrame();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
    }

    [TestMethod]
    public void AWalkIntoRange_ArrivesOnlyOnceThePlayerMayAct()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), isLit: true);
        var chest = scene.Chest(14, 10);
        scene.RunFrames(2);
        var actionLocks = scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>();
        bool? wasLockedOnArrival = null;
        scene.Walk.Stopped += reason =>
        {
            if (reason == PlayerWalkStop.Arrived)
            {
                wasLockedOnArrival = ActionLockGate.IsBlocked(actionLocks, scene.PlayerEntityId, scene.Session.SimulationClock.CurrentFrame);
            }
        };
        var spec = new TargetingSpec(Engine.Tiles.TargetShape.Adjacent, MaximumRange: 0, Anchor: Engine.Tiles.TargetAnchor.Caster);

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(Tile(14, 10), spec)));
        Assert.AreEqual(chest, scene.Walk.FollowedEntityId, "A swing at a clicked creature follows it: Game picks it, from the aimed tile.");
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Last());
        Assert.IsFalse(wasLockedOnArrival, "What it uses on arrival waits on the lock: it arrives when the lock has cleared.");
        Assert.AreEqual(13, scene.PlayerPosition.X, "An Adjacent swing walks up beside what was clicked.");
    }
}
