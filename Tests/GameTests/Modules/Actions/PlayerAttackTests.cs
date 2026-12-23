using Engine.Math;
using Game.Blueprints.Objects;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Mana.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>PlayerCommands.Attack: the DefaultAttack slot's action used on the thing asked for, walking into range first, again and again until something ends it.</summary>
[TestClass]
public sealed class PlayerAttackTests
{
    private static readonly Vector3Int Start = Tile(10, 10);

    private static Vector3Int Tile(int x, int y) => new(x, y, (int)MapLayer.Ground);

    /// <summary>A lit scene past the staggered action lock a spawn starts with.</summary>
    private static PlayerSessionScene LitScene()
    {
        var scene = new PlayerSessionScene(Start, isLit: true);
        scene.RunFrames(60);
        return scene;
    }

    /// <summary>Something with health that neither moves nor fights back, with enough of it to outlast every test here unless given less.</summary>
    private static int Target(PlayerSessionScene scene, int x, int y, byte side = 1, float health = 100_000f)
    {
        var target = scene.Session.Internals.Factory.Spawn(new SpawnRequest(scene.Session.Catalogs.Definitions.GetId(AntiLiteracyShrine.Id), x, y) with { Size = new Vector2Byte(side, side) });
        using var write = scene.Session.EcsContext.ComponentManager.GetPackedPool<SimpleHealthComponent>().TryWrite(target);
        Assert.IsTrue(write.Found);
        write.Value = new SimpleHealthComponent(health, health);
        return target;
    }

    private static bool Use(PlayerSessionScene scene, Guid actionId, Vector3Int aim, Vector3Int? step = null) =>
        scene.Commands.QueueAction(actionId, scene.Session.Views.TargetingView.Select(
            scene.PlayerEntityId, TestContent.Action(actionId).Activator, TargetingMode.Ground, aim, scene.Session.SimulationClock.CurrentFrame), step);

    /// <summary>The frame the player's action lock ends on.</summary>
    private static long LockEndsAtFrame(PlayerSessionScene scene) =>
        scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>().GetReadonly(scene.PlayerEntityId).UnlockedAtFrame;

    private static float DamageTo(PlayerSessionScene scene, int entityId)
    {
        Assert.IsTrue(scene.Session.Views.HealthView.TryGetTotals(entityId, out var current, out var maximum));
        return maximum - current;
    }

    private static void BindDefaultAttack(PlayerSessionScene scene, Guid actionId)
    {
        var components = scene.Session.EcsContext.ComponentManager;
        components.Merge(scene.PlayerEntityId, new ActionInstanceComponent(actionId, overrideDefinition: null));
        var bindings = components.GetMultiPool<ActionHotkeyBindingComponent>();
        ActionHotkeyBindingQueries.Unbind(bindings, scene.PlayerEntityId, HotkeySlot.DefaultAttack);
        components.Merge(scene.PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.DefaultAttack, actionId));
    }

    private static List<(Guid ActionId, long Frame, Vector3Int From)> RecordUses(PlayerSessionScene scene)
    {
        var uses = new List<(Guid, long, Vector3Int)>();
        scene.Session.EcsContext.EventBus.Subscribe<ActivationUsedEvent>(used =>
        {
            if (used.EntityId == scene.PlayerEntityId)
            {
                uses.Add((used.DefinitionId, scene.Frame, scene.PlayerPosition));
            }
        });
        return uses;
    }

    private static PlayerAttackRefusal Attack(PlayerSessionScene scene, int target, bool standsInPlace = false) =>
        scene.Commands.Attack(target, standsInPlace).Refusal;

    [TestMethod]
    public void InRange_ItIsUsedAtOnce_AndHitsOnlyWhatWasAskedFor()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 11, 10);
        var bystander = Target(scene, 11, 11);
        var frame = scene.Frame;

        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, target));
        scene.RunFrames(200);

        Assert.AreEqual((BuiltInActionIds.Punch, frame + 1, Start), uses[0]);
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
        Assert.AreEqual(0f, DamageTo(scene, bystander));
        Assert.AreEqual("Punch", scene.Commands.AttackName);
    }

    [TestMethod]
    public void OutOfRange_ItWalksBesideTheTarget_ThenIsUsed()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 18, 10);

        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, target));
        Assert.AreEqual("Punch", scene.Commands.AttackName);
        scene.RunFrames(900);

        Assert.AreEqual(Tile(17, 10), uses[0].From);
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
        Assert.IsFalse(scene.Walk.IsWalking);
    }

    [TestMethod]
    public void ARangedAttack_StopsAsSoonAsItHasRange()
    {
        var scene = LitScene();
        BindDefaultAttack(scene, BuiltInActionIds.Spark);
        var uses = RecordUses(scene);
        var target = Target(scene, 20, 10);

        Attack(scene, target);
        scene.RunFrames(900);

        Assert.AreEqual(Tile(15, 10), uses[0].From, "A range of 5.");
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATargetThatMovesOnTheWay_IsFollowedAndHit(bool isRanged)
    {
        var scene = LitScene();
        if (isRanged)
        {
            BindDefaultAttack(scene, BuiltInActionIds.Spark);
        }

        var uses = RecordUses(scene);
        var target = Target(scene, 20, 10);
        Attack(scene, target);
        scene.RunUntilMoved();

        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(target, Tile(16, 18)));
        scene.RunFrames(900);

        Assert.IsNotEmpty(uses);
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
    }

    [TestMethod]
    public void AMeleeAttackMidStep_GoesAtOnce_AndEndsTheWalk()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 12, 11);
        scene.Commands.MoveTo(Tile(20, 10));
        scene.RunUntilMoved();
        var pressedAtFrame = scene.Frame;

        Attack(scene, target);
        Assert.IsFalse(scene.Walk.IsWalking);
        scene.RunFrames(200);

        Assert.AreEqual((BuiltInActionIds.Punch, pressedAtFrame + 1, Tile(11, 10)), uses[0]);
        Assert.AreEqual(Tile(11, 10), scene.PlayerPosition);
    }

    [TestMethod]
    public void EachUse_GoesOnTheFirstFrameItIsReady()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        Attack(scene, Target(scene, 11, 10));
        long? expectedFrame = scene.Frame + 1;

        for (var frame = 0; frame < 400; frame++)
        {
            var before = uses.Count;
            scene.RunFrame();
            Assert.AreEqual(scene.Frame == expectedFrame, uses.Count > before, $"Frame {scene.Frame}, expected {expectedFrame}");
            if (uses.Count > before)
            {
                expectedFrame = LockEndsAtFrame(scene);
            }
        }

        Assert.IsGreaterThan(3, uses.Count);
    }

    [TestMethod]
    public void AskedForAgainOnTheSameTarget_NothingChanges()
    {
        static long[] UseFrames(int framesBetweenClicks)
        {
            var scene = LitScene();
            var uses = RecordUses(scene);
            var target = Target(scene, 11, 10);
            Attack(scene, target);
            for (var frame = 0; frame < 300; frame++)
            {
                if (framesBetweenClicks > 0 && frame % framesBetweenClicks == 0)
                {
                    Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, target));
                }

                scene.RunFrame();
            }

            return [.. uses.Select(use => use.Frame)];
        }

        CollectionAssert.AreEqual(UseFrames(0), UseFrames(3));
    }

    [TestMethod]
    public void ItWaitsForTheLock_HoweverLong()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        ActionLockGate.Lock(scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>(), scene.PlayerEntityId, scene.Frame, 100);
        var lockEndsAtFrame = LockEndsAtFrame(scene);

        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, Target(scene, 11, 10)));
        scene.RunFrames(150);

        Assert.AreEqual(lockEndsAtFrame, uses[0].Frame);
    }

    [TestMethod]
    public void ItEndsWhenTheTargetDies_AndNeverPicksAnother()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 11, 10, health: 25f);
        var bystander = Target(scene, 11, 11);
        Attack(scene, target);
        scene.RunFrames(600);

        var usesUntilDeath = uses.Count;
        Assert.IsGreaterThan(1, usesUntilDeath);
        Assert.IsTrue(scene.Session.EcsContext.ComponentManager.GetPackedPool<DeadComponent>().Has(target));
        Assert.IsNull(scene.Commands.AttackName);
        scene.RunFrames(200);

        Assert.HasCount(usesUntilDeath, uses);
        Assert.AreEqual(0f, DamageTo(scene, bystander));
        Assert.AreEqual(Start, scene.PlayerPosition);
    }

    [TestMethod]
    public void AnEntityReusingAGoneTargetsId_IsNeverAttacked()
    {
        var scene = LitScene();
        var target = Target(scene, 11, 10);
        Attack(scene, target);
        scene.RunFrames(2);

        scene.Session.EcsContext.EntityManager.DestroyEntity(target);
        var successor = Target(scene, 11, 10);
        Assert.AreEqual(target, successor, "The id is reused at once.");
        scene.RunFrames(200);

        Assert.AreEqual(0f, DamageTo(scene, successor));
        Assert.IsNull(scene.Commands.AttackName);
    }

    [TestMethod]
    public void ATargetThatCanNoLongerBeSeen_EndsIt()
    {
        var scene = LitScene();
        var target = Target(scene, 11, 10);
        Attack(scene, target);
        scene.RunFrames(2);

        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(target, Tile(46, 10)));
        scene.RunFrames(100);

        Assert.IsNull(scene.Commands.AttackName);
        Assert.AreEqual(Start, scene.PlayerPosition);
    }

    [TestMethod]
    public void ATargetThatLeavesRange_IsFollowed_AndTheAttackGoesOn()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 11, 10);
        Attack(scene, target);
        scene.RunFrames(100);
        var usesBefore = uses.Count;

        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(target, Tile(18, 14)));
        scene.RunFrames(600);

        Assert.IsGreaterThan(usesBefore + 1, uses.Count);
        Assert.AreNotEqual(Start, scene.PlayerPosition);
        Assert.IsNotNull(scene.Commands.AttackName);
    }

    [TestMethod]
    public void ADodge_LeavesItGoing_WalkingBackIntoRange()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        Attack(scene, Target(scene, 11, 10));
        scene.RunFrames(5);

        Assert.IsTrue(Use(scene, BuiltInActionIds.Dodge, Start, step: new Vector3Int(-1, 0, 0)));
        scene.RunFrames(2);
        Assert.AreEqual(Tile(9, 10), scene.PlayerPosition);
        uses.Clear();
        scene.RunFrames(400);

        Assert.IsGreaterThan(1, uses.Count);
        Assert.IsTrue(uses.All(use => use.ActionId == BuiltInActionIds.Punch && use.From.X == 10));
    }

    [TestMethod]
    public void ADodgeDuringItsOwnWindup_StepsAway_ThenTheAttackGoesOn()
    {
        var scene = LitScene();
        BindDefaultAttack(scene, BuiltInActionIds.PowerAttack);
        var windups = scene.Session.EcsContext.ComponentManager.GetPackedPool<PendingWindupComponent>();
        Attack(scene, Target(scene, 11, 10));
        scene.RunFrames(5);
        Assert.IsTrue(windups.Has(scene.PlayerEntityId));

        Assert.IsTrue(Use(scene, BuiltInActionIds.Dodge, Start, step: new Vector3Int(-1, 0, 0)));
        scene.RunFrames(2);

        Assert.AreEqual(Tile(9, 10), scene.PlayerPosition);
        var uses = RecordUses(scene);
        scene.RunFrames(400);
        Assert.IsNotEmpty(uses);
        Assert.IsTrue(uses.All(use => use.ActionId == BuiltInActionIds.PowerAttack && use.From.X == 10));
    }

    [TestMethod]
    public void AUseConfirmedTheFrameAfterADodge_GoesFromTheTileDodgedTo()
    {
        var scene = LitScene();
        var target = Target(scene, 8, 10);
        Assert.IsTrue(Use(scene, BuiltInActionIds.Dodge, Start, step: new Vector3Int(-1, 0, 0)));
        scene.RunFrame();
        var uses = RecordUses(scene);

        Assert.IsTrue(Use(scene, BuiltInActionIds.QuickAttack, Start));
        scene.RunFrames(3);

        Assert.AreEqual(Tile(9, 10), scene.PlayerPosition);
        Assert.AreEqual((BuiltInActionIds.QuickAttack, Tile(9, 10)), uses.Select(use => (use.ActionId, use.From)).Single());
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
    }

    [TestMethod]
    public void AStagger_OnlyPausesIt()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        Attack(scene, Target(scene, 11, 10));
        scene.RunFrames(5);
        ActionLockGate.Lock(scene.Session.EcsContext.ComponentManager.GetPackedPool<ActionLockComponent>(), scene.PlayerEntityId, scene.Frame, 90);
        scene.Session.EcsContext.EventBus.Publish(new EntityInterruptedEvent(scene.PlayerEntityId, ActionSource.Admin, InterruptionCause.Stagger));
        var lockEndsAtFrame = LockEndsAtFrame(scene);

        scene.RunFrames(200);

        Assert.AreEqual(lockEndsAtFrame, uses[1].Frame);
        Assert.IsNotNull(scene.Commands.AttackName);
    }

    [TestMethod]
    public void ACostThatCannotBePaid_EndsItOnThatUse_TakingNothing()
    {
        var scene = LitScene();
        BindDefaultAttack(scene, BuiltInActionIds.MagicMissile);
        var uses = RecordUses(scene);
        var manaPool = scene.Session.EcsContext.ComponentManager.GetPackedPool<ManaComponent>();
        using (var mana = manaPool.TryWrite(scene.PlayerEntityId))
        {
            Assert.IsTrue(mana.Found);
            mana.Value.CurrentMana = 11f;
        }

        var refusals = new List<(PlayerAttackResult Result, float Mana)>();
        scene.Commands.AttackRefused += (_, result) => refusals.Add((result, manaPool.GetReadonly(scene.PlayerEntityId).CurrentMana));
        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, Target(scene, 14, 10)));
        for (var frame = 0; frame < 600 && refusals.Count == 0; frame++)
        {
            scene.RunFrame();
        }

        var (refused, manaLeft) = refusals.Single();
        Assert.AreEqual(PlayerAttackRefusal.Blocked, refused.Refusal);
        Assert.IsGreaterThan(1, uses.Count);
        Assert.IsLessThan(5f, manaLeft);
        Assert.IsGreaterThan(0f, manaLeft);
        var usesPaidFor = uses.Count;
        scene.RunFrames(600);

        Assert.HasCount(usesPaidFor, uses, "Regained mana doesn't start it again.");
        Assert.IsNull(scene.Commands.AttackName);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CancellingAWindup_EndsItOnlyWhenTheWindupIsItsOwn(bool isItsOwn)
    {
        var scene = LitScene();
        var windups = scene.Session.EcsContext.ComponentManager.GetPackedPool<PendingWindupComponent>();
        var target = Target(scene, 11, 10);
        if (isItsOwn)
        {
            BindDefaultAttack(scene, BuiltInActionIds.PowerAttack);
            Attack(scene, target);
            scene.RunFrames(5);
        }
        else
        {
            Assert.IsTrue(Use(scene, BuiltInActionIds.PowerAttack, Start));
            scene.RunFrames(5);
            Attack(scene, target);
        }

        Assert.IsTrue(windups.Has(scene.PlayerEntityId));
        Assert.IsTrue(scene.Commands.TryCancelWindup(scene.Frame));
        scene.RunFrames(200);

        Assert.AreEqual(isItsOwn, scene.Commands.AttackName is null);
        Assert.AreEqual(isItsOwn, DamageTo(scene, target) == 0f);
        Assert.IsFalse(windups.Has(scene.PlayerEntityId));
    }

    [TestMethod]
    public void ADelayedAttack_WindsUpAgainEachTime()
    {
        var scene = LitScene();
        BindDefaultAttack(scene, BuiltInActionIds.PowerAttack);
        var uses = RecordUses(scene);
        Attack(scene, Target(scene, 11, 10));

        scene.RunFrames(900);

        Assert.IsGreaterThan(1, uses.Count);
        Assert.IsTrue(uses.All(use => use.ActionId == BuiltInActionIds.PowerAttack));
    }

    [TestMethod]
    [DataRow("Move")]
    [DataRow("Walk")]
    [DataRow("Action")]
    [DataRow("FreeCast")]
    [DataRow("Toggle")]
    [DataRow("Item")]
    [DataRow("Stop")]
    [DataRow("Rebind")]
    [DataRow("Unbind")]
    [DataRow("Teleport")]
    [DataRow("Death")]
    public void MidFight_WhatThePlayerDoesInstead_EndsIt(string what)
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var components = scene.Session.EcsContext.ComponentManager;
        Attack(scene, Target(scene, 11, 10));
        scene.RunFrames(2);
        var lockEndsAtFrame = LockEndsAtFrame(scene);
        while (scene.Frame < lockEndsAtFrame - 5)
        {
            scene.RunFrame();
        }

        switch (what)
        {
            case "Move":
                scene.Commands.QueueMove(new Vector3Int(0, 1, 0));
                break;
            case "Walk":
                Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveTo(Tile(6, 10)));
                break;
            case "Action":
                Assert.IsTrue(Use(scene, BuiltInActionIds.QuickAttack, Start));
                break;
            case "FreeCast":
                Assert.IsTrue(Use(scene, BuiltInActionIds.BattleFury, Start));
                break;
            case "Toggle":
                Assert.IsTrue(Use(scene, BuiltInActionIds.Lantern, Start));
                break;
            case "Item":
                Assert.IsTrue(scene.Commands.QueueItemActivation(
                    InventoryActions.AddItem(components, scene.PlayerEntityId, BuiltInItemIds.HealthPotion, quantity: 1), TargetSelection.Ground(Start)));
                break;
            case "Stop":
                Assert.IsTrue(scene.Commands.StopWalking());
                break;
            case "Rebind":
                BindDefaultAttack(scene, BuiltInActionIds.Spark);
                break;
            case "Unbind":
                ActionHotkeyBindingQueries.Unbind(components.GetMultiPool<ActionHotkeyBindingComponent>(), scene.PlayerEntityId, HotkeySlot.DefaultAttack);
                break;
            case "Teleport":
                Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(scene.PlayerEntityId, Tile(10, 11)));
                break;
            case "Death":
                scene.Session.EcsContext.EventBus.Publish(new EntityDiedEvent(scene.PlayerEntityId, ActionSource.Admin));
                break;
        }

        scene.RunFrames(300);

        Assert.IsNull(scene.Commands.AttackName);
        Assert.HasCount(1, uses.Where(use => use.ActionId is var actionId && (actionId == BuiltInActionIds.Punch || actionId == BuiltInActionIds.Spark)).ToList());
    }

    [TestMethod]
    public void AnotherTarget_ReplacesTheFirst()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var first = Target(scene, 18, 10);
        var second = Target(scene, 10, 16);
        Attack(scene, first);
        scene.RunUntilMoved();

        Attack(scene, second);
        scene.RunFrames(900);

        Assert.IsNotEmpty(uses);
        Assert.AreEqual(0f, DamageTo(scene, first));
        Assert.IsGreaterThan(0f, DamageTo(scene, second));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DuringAWindup_ItStartsAfterItInRange_AndIsRefusedOutOfRange(bool isInRange)
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, isInRange ? 11 : 16, 10);
        var powerAttack = TestContent.Action(BuiltInActionIds.PowerAttack);
        Assert.IsTrue(scene.Commands.QueueAction(powerAttack.Id, scene.Session.Views.TargetingView.Select(scene.PlayerEntityId, powerAttack.Activator, TargetingMode.Ground, Tile(9, 10), scene.Session.SimulationClock.CurrentFrame)));
        scene.RunFrames(5);
        Assert.IsTrue(scene.Session.EcsContext.ComponentManager.GetPackedPool<PendingWindupComponent>().Has(scene.PlayerEntityId));

        Assert.AreEqual(isInRange ? PlayerAttackRefusal.None : PlayerAttackRefusal.DuringWindup, Attack(scene, target));
        scene.RunFrames(400);

        CollectionAssert.AreEqual(isInRange ? new[] { powerAttack.Id, BuiltInActionIds.Punch } : [powerAttack.Id], uses.Select(use => use.ActionId).Distinct().ToArray());
    }

    [TestMethod]
    public void WhatCannotBePaidFor_IsBlocked_AndStartsNothing()
    {
        var scene = LitScene();
        BindDefaultAttack(scene, BuiltInActionIds.MagicMissile);
        var target = Target(scene, 40, 10);
        using (var mana = scene.Session.EcsContext.ComponentManager.GetPackedPool<ManaComponent>().TryWrite(scene.PlayerEntityId))
        {
            Assert.IsTrue(mana.Found);
            mana.Value.CurrentMana = 0f;
        }

        var result = scene.Commands.Attack(target);

        Assert.AreEqual(PlayerAttackRefusal.Blocked, result.Refusal);
        Assert.AreEqual(result.Blocker, scene.Commands.DefaultAttackBlocker);
        Assert.IsFalse(scene.Walk.IsWalking);
        Assert.IsNull(scene.Commands.AttackName);
    }

    [TestMethod]
    public void AnUnboundSlot_HasNothingToAttackWith()
    {
        var scene = LitScene();
        ActionHotkeyBindingQueries.Unbind(scene.Session.EcsContext.ComponentManager.GetMultiPool<ActionHotkeyBindingComponent>(), scene.PlayerEntityId, HotkeySlot.DefaultAttack);

        Assert.IsNull(scene.Commands.DefaultAttackBlocker);
        Assert.AreEqual(PlayerAttackRefusal.NoAttackBound, Attack(scene, Target(scene, 11, 10)));
    }

    [TestMethod]
    public void AWalledOffTarget_IsOutOfReach()
    {
        var scene = LitScene();
        var target = Target(scene, 18, 10);
        for (var x = 16; x <= 20; x++)
        {
            for (var y = 8; y <= 12; y++)
            {
                if (x is 16 or 20 || y is 8 or 12)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.RunFrames(2);
        var refusal = Attack(scene, target);

        Assert.IsTrue(refusal is PlayerAttackRefusal.OutOfReach or PlayerAttackRefusal.TargetGone, refusal.ToString());
        Assert.IsNull(scene.Commands.AttackName);
        Assert.IsFalse(scene.Walk.IsWalking);
    }

    [TestMethod]
    public void StandingInPlace_InRange_ItRepeats_UntilTheTargetLeavesReach()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 11, 10);

        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, target, standsInPlace: true));
        scene.RunFrames(200);
        Assert.IsGreaterThan(1, uses.Count);
        Assert.IsGreaterThan(0f, DamageTo(scene, target));

        Assert.IsTrue(scene.Session.Internals.Teleporter.TryTeleport(target, Tile(13, 10)));
        uses.Clear();
        scene.RunFrames(200);

        Assert.IsEmpty(uses);
        Assert.IsNull(scene.Commands.AttackName);
        Assert.AreEqual(Start, scene.PlayerPosition);
    }

    [TestMethod]
    public void StandingInPlace_OutOfRange_ItIsUsedOnceTowardTheTarget()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 13, 10);

        Assert.AreEqual(PlayerAttackRefusal.None, Attack(scene, target, standsInPlace: true));
        scene.RunFrames(300);

        Assert.AreEqual(Start, uses.Single().From);
        Assert.AreEqual(Start, scene.PlayerPosition);
        Assert.AreEqual(0f, DamageTo(scene, target));
        Assert.IsNull(scene.Commands.AttackName);
    }

    [TestMethod]
    public void ALargeTarget_IsHitFromBesideItsNearestTile()
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 16, 9, side: 3);

        Attack(scene, target);
        scene.RunFrames(900);

        Assert.AreEqual(15, uses[0].From.X);
        Assert.IsGreaterThan(0f, DamageTo(scene, target));
    }

    [TestMethod]
    [DataRow("Move")]
    [DataRow("Walk")]
    [DataRow("Use")]
    [DataRow("Stop")]
    [DataRow("HeldKey")]
    public void SomethingElseThePlayerDoes_EndsIt(string what)
    {
        var scene = LitScene();
        var uses = RecordUses(scene);
        var target = Target(scene, 18, 10);
        Attack(scene, target);
        scene.RunUntilMoved();

        switch (what)
        {
            case "Move":
                scene.Commands.QueueMove(new Vector3Int(0, 1, 0));
                break;
            case "Walk":
                scene.Commands.MoveTo(Tile(12, 16));
                break;
            case "Use":
                Assert.IsTrue(scene.Commands.QueueAction(BuiltInActionIds.QuickAttack, scene.Session.Views.TargetingView.Select(
                    scene.PlayerEntityId, TestContent.Action(BuiltInActionIds.QuickAttack).Activator, TargetingMode.Ground, scene.PlayerPosition, scene.Session.SimulationClock.CurrentFrame)));
                break;
            case "Stop":
                Assert.IsTrue(scene.Commands.StopWalking());
                break;
            case "HeldKey":
                for (var frame = 0; frame < 60; frame++)
                {
                    scene.Commands.Flush(new Vector3Int(0, 1, 0));
                    scene.RunFrame();
                }

                break;
        }

        scene.RunFrames(900);

        Assert.IsNull(scene.Commands.AttackName);
        Assert.IsFalse(uses.Any(use => use.ActionId == BuiltInActionIds.Punch));
        Assert.AreEqual(0f, DamageTo(scene, target));
    }

    [TestMethod]
    public void WhatAClickAttacks_IsAliveWithHealthAndNoWindow()
    {
        var scene = LitScene();
        var shrine = Target(scene, 14, 10);
        var chest = scene.Chest(14, 12);
        var shop = scene.Session.Internals.Factory.Spawn(new SpawnRequest(scene.Session.Catalogs.Definitions.GetId(PotionShop.Id), 14, 14));
        var torch = scene.Session.Internals.Factory.Spawn(new SpawnRequest(scene.Session.Catalogs.Definitions.GetId(WallTorch.Id), 14, 16));
        bool CanBeAttacked(int entityId) => scene.Session.Views.MapView.GetInteraction(entityId).CanBeAttacked;

        Assert.IsTrue(CanBeAttacked(shrine));
        Assert.IsFalse(CanBeAttacked(chest));
        Assert.IsFalse(CanBeAttacked(shop));
        Assert.IsFalse(CanBeAttacked(torch));
        Assert.IsFalse(CanBeAttacked(scene.PlayerEntityId));
    }
}
