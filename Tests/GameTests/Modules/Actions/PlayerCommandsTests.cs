using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Tags;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Menus;
using Tests.Presentation;
using UIEngine.UI;

namespace Tests.GameTests.Modules.Actions;

[TestClass]
public sealed class PlayerCommandsTests
{
    private const int PlayerEntityId = 1;
    private const int LockEndsAtFrame = 60;
    private static readonly Vector3Int PlayerPosition = new(5, 5, 0);
    private static readonly Vector3Int North = new(5, 4, 0);
    private static readonly Guid SelfActionId = Guid.Parse("7d1b6b8e-3f0a-4a57-9a55-1c2f3e4d5a61");

    private sealed class Harness
    {
        public required ActionTargetingController ActionTargeting { get; init; }
        public required PlayerMovementController Movement { get; init; }
        public required PlayerCommands Buffer { get; init; }
        public required SimulationClock Clock { get; init; }
        public required ComponentManager ComponentManager { get; init; }
        public required EventBus EventBus { get; init; }
        public required EntityActions Actions { get; init; }
        public required uint PotionStackInstanceId { get; init; }

        private KeyboardState _previous;

        public Vector3Int? NextMapPosition => ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition;
        public bool HasPendingAction => ComponentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId);
        public bool HasPendingItemActivation => ComponentManager.GetPackedPool<PendingItemActivationComponent>().Has(PlayerEntityId);
        public Guid PendingActionId => ComponentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId).ActionId;

        public void Frame(long frame, params Keys[] held)
        {
            Clock.Advance(frame);
            var current = new KeyboardState(held);
            Movement.HandleInput(current, _previous, new HashSet<Keys>());
            _previous = current;
        }

        public void ConfirmSelfAction(long frame)
        {
            Clock.Advance(frame);
            ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot1);
            ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot1);
        }

        public void DodgeEast(long frame)
        {
            Clock.Advance(frame);
            ActionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.F, Keys.D), new KeyboardState());
        }
    }

    private static Harness Build(bool locked = true)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)));
        world.PlayerEntityId = PlayerEntityId;
        var mapViewState = new MapViewState();

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));

        TestTransforms.Set(componentManager, PlayerEntityId, new TransformComponent(PlayerPosition, new Vector2Byte(1, 1)));
        componentManager.Merge(PlayerEntityId, new MovementComponent(null, null));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: locked ? LockEndsAtFrame : 0u));
        if (locked)
        {
            MovementCooldown.StartWindup(componentManager.GetPackedPool<MovementComponent>(), PlayerEntityId, (ushort)LockEndsAtFrame, LockEndsAtFrame);
        }

        componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 5));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(SelfActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(BuiltInActionIds.Dodge, overrideDefinition: null));
        componentManager.GetMultiPool<ActionHotkeyBindingComponent>().Add(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot1, SelfActionId));
        componentManager.GetMultiPool<ActionHotkeyBindingComponent>().Add(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.DefaultAttack, BuiltInActionIds.Dodge));

        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(new ActionDefinition(
            SelfActionId, "Test Self Action", null, "*", Color.White, [GameTags.TargetingSelf],
            Effects: [Effect.None],
            Activator: new SpellActivator(
                new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster),
                new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        actionCatalog.Register(TestContent.Action(BuiltInActionIds.Dodge));

        var potionStackInstanceId = InventoryActions.AddItemWithOverride(componentManager, PlayerEntityId, TestContent.Item(BuiltInItemIds.HealthPotion), quantity: 1);

        var clock = new SimulationClock();
        var eventBus = new EventBus();
        var entityActions = TestActionStateViews.EntityActions(componentManager, actionCatalog);
        var playerCommands = new PlayerCommands(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetMultiPool<InventoryItemStackComponent>(),
            new ItemCatalog(),
            clock,
            entityActions,
            TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys),
            eventBus);

        var camera = TestMapCameras.Over(world);
        var actionTargeting = new ActionTargetingController(
            world,
            mapViewState,
            camera,
            new UiLayerStack(),
            new ItemCatalog(),
            new TransformView(componentManager),
            new HotkeyBindingView(componentManager),
            new InventoryView(componentManager, new ItemCatalog()),
            TestActionStateViews.Over(componentManager, actionCatalog),
            TestActionStateViews.Targeting(componentManager, world, actionCatalog),
            playerCommands,
            simulationClock: clock, dropPlacement: new TestPlayerItemDrops(), menuCommands: new MenuCommandCatalog());

        return new Harness
        {
            ActionTargeting = actionTargeting,
            Movement = new PlayerMovementController(playerCommands, playerWalk: null, camera),
            Buffer = playerCommands,
            Clock = clock,
            ComponentManager = componentManager,
            EventBus = eventBus,
            Actions = entityActions,
            PotionStackInstanceId = potionStackInstanceId,
        };
    }

    [TestMethod]
    public void ActionConfirmedDuringTheLock_WaitsAndIsWrittenForTheFrameTheLockClears()
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);
        harness.Frame(LockEndsAtFrame - 2);
        Assert.IsFalse(harness.HasPendingAction);

        harness.Frame(LockEndsAtFrame - 1);
        Assert.AreEqual(SelfActionId, harness.PendingActionId);
    }

    [TestMethod]
    public void ActionConfirmedWhileFree_IsWrittenTheSameFrame()
    {
        var harness = Build(locked: false);

        harness.ConfirmSelfAction(10);

        Assert.AreEqual(SelfActionId, harness.PendingActionId);
    }

    [TestMethod]
    public void ActionOlderThanTheBufferWindow_IsDropped()
    {
        var harness = Build();

        harness.ConfirmSelfAction(LockEndsAtFrame - PlayerCommands.ExpiryFrames);
        harness.Frame(LockEndsAtFrame);

        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    public void ActionQueuedJustBeforeItsCooldownEnds_IsWrittenForTheFrameItEnds()
    {
        var harness = Build(locked: false);
        harness.Clock.Advance(10);
        harness.Actions.SetCooldown(PlayerEntityId, SelfActionId, 2, now: 10);

        Assert.IsTrue(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));
        Assert.IsFalse(harness.HasPendingAction);

        harness.Frame(11);
        Assert.AreEqual(SelfActionId, harness.PendingActionId);
    }

    [TestMethod]
    public void ActionWhoseCooldownOutlastsTheBuffer_IsRefused_AndLeavesTheBufferedCommand()
    {
        var harness = Build();
        harness.Clock.Advance(50);
        Assert.IsTrue(harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition)));
        harness.Actions.SetCooldown(PlayerEntityId, SelfActionId, (ushort)(PlayerCommands.ExpiryFrames + 5), now: 50);

        Assert.IsFalse(harness.Buffer.CanQueueAction(SelfActionId));
        Assert.IsFalse(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));

        harness.Frame(LockEndsAtFrame);
        Assert.IsTrue(harness.HasPendingItemActivation);
        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    public void ActionOrItemConfirmedTooEarlyInALongLock_IsRefused()
    {
        var harness = Build();
        harness.Clock.Advance(LockEndsAtFrame - PlayerCommands.ExpiryFrames);

        Assert.IsFalse(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));
        Assert.IsFalse(harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition)));

        harness.Clock.Advance(LockEndsAtFrame - PlayerCommands.ExpiryFrames + 1);

        Assert.IsTrue(harness.Buffer.CanQueueAction(SelfActionId));
        Assert.IsTrue(harness.Buffer.CanQueueItemActivation(harness.PotionStackInstanceId));
    }

    private static PackedComponentPool<MovementComponent> MovementsOf(Harness harness) => harness.ComponentManager.GetPackedPool<MovementComponent>();

    [TestMethod]
    [DataRow(false, DisplayName = "Action")]
    [DataRow(true, DisplayName = "Item")]
    public void AUsePressedEarlyInALongStep_IsKeptPastTheBufferWindow_AndGoesTheFrameTheStepEnds(bool usesItem)
    {
        var harness = Build(locked: false);
        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 10, stepFrames: 90);
        harness.Frame(10, Keys.W);

        Assert.IsTrue(usesItem
            ? harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition))
            : harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));

        for (var frame = 11; frame < 99; frame++)
        {
            harness.Frame(frame, Keys.W);
            Assert.IsFalse(harness.HasPendingAction || harness.HasPendingItemActivation, $"Frame {frame}: the step is still under way.");
        }

        harness.Frame(99, Keys.W);
        Assert.AreEqual(usesItem, harness.HasPendingItemActivation);
        Assert.AreEqual(!usesItem, harness.HasPendingAction);
        Assert.IsNull(harness.NextMapPosition, "The use goes before the held key's next step.");
    }

    [TestMethod]
    public void AUseWaitingForTheLock_OutlastsAStepThatStartsAfterItWasAccepted()
    {
        var harness = Build();
        harness.Clock.Advance(50);
        Assert.IsTrue(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));
        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 51, stepFrames: 42);

        for (var frame = 51; frame < 92; frame++)
        {
            harness.Frame(frame);
            Assert.IsFalse(harness.HasPendingAction);
        }

        harness.Frame(92);
        Assert.AreEqual(SelfActionId, harness.PendingActionId, "The lock cleared at 60, the step ends at 93, and the 0.25 s window closed at 65.");
    }

    [TestMethod]
    public void AUseWhoseLockOutlastsBothTheStepAndTheBufferWindow_IsRefused()
    {
        var harness = Build();
        harness.Clock.Advance(10);
        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 10, stepFrames: 30);

        Assert.IsFalse(harness.Buffer.CanQueueAction(SelfActionId), "The step ends at 40, the lock at 60.");

        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 10, stepFrames: 50);
        Assert.IsTrue(harness.Buffer.CanQueueAction(SelfActionId), "Both end at 60.");
    }

    [TestMethod]
    public void AUsePressedEarlyInAWindup_IsRefused_ThoughTheWindupHoldsMovementToo()
    {
        var harness = Build();
        harness.Clock.Advance(10);
        MovementCooldown.StartWindup(MovementsOf(harness), PlayerEntityId, windupFrames: 50, endsAtFrame: LockEndsAtFrame);

        Assert.IsFalse(harness.Buffer.CanQueueAction(SelfActionId));
        Assert.IsFalse(harness.Buffer.CanQueueItemActivation(harness.PotionStackInstanceId));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Action")]
    [DataRow(true, DisplayName = "Item")]
    public void AUsePressedAsTheNextStepIsWritten_GoesBeforeThatStep(bool usesItem)
    {
        var harness = Build(locked: false);
        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 0, stepFrames: 30);
        harness.Frame(28, Keys.W);
        Assert.IsNull(harness.NextMapPosition);
        harness.Frame(29, Keys.W);
        Assert.AreEqual(North, harness.NextMapPosition, "Written a frame early, for the frame the step ends on.");

        Assert.IsTrue(usesItem
            ? harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition))
            : harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));
        Assert.IsNull(harness.NextMapPosition);

        harness.Frame(29, Keys.W);
        Assert.IsTrue(usesItem ? harness.HasPendingItemActivation : harness.HasPendingAction);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Action")]
    [DataRow(true, DisplayName = "Item")]
    public void AUsePressedInTheSameFrameAsATappedMove_GoesFirst_AndTheMoveFollows(bool usesItem)
    {
        var harness = Build(locked: false);
        harness.Clock.Advance(10);
        harness.Buffer.QueueMove(new Vector3Int(0, -1, 0));
        Assert.AreEqual(North, harness.NextMapPosition);

        Assert.IsTrue(usesItem
            ? harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition))
            : harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));
        Assert.IsNull(harness.NextMapPosition);

        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        harness.ComponentManager.GetPackedPool<PendingItemActivationComponent>().Remove(PlayerEntityId);
        harness.Frame(11);
        Assert.AreEqual(North, harness.NextMapPosition);
    }

    [TestMethod]
    public void ADodgePressedInTheSameFrameAsATappedMove_ReplacesTheMove()
    {
        var harness = Build(locked: false);
        harness.Clock.Advance(10);
        harness.Buffer.QueueMove(new Vector3Int(0, -1, 0));

        harness.DodgeEast(10);
        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        harness.Frame(11);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void AMoveAlreadyTaken_IsNotTakenAgainAfterALaterUse()
    {
        var harness = Build(locked: false);
        harness.Clock.Advance(10);
        harness.Buffer.QueueMove(new Vector3Int(0, -1, 0));
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, new TransformComponent(North, new Vector2Byte(1, 1)));

        Assert.IsTrue(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(North)));
        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        harness.Frame(11);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void DuringAWindup_AStepIsNotWrittenEarly()
    {
        var harness = Build();
        harness.ComponentManager.Merge(PlayerEntityId, PendingWindupComponent.ForAction(TestContent.Action(BuiltInActionIds.Fireball), TestSelections.At(PlayerPosition), LockEndsAtFrame));

        harness.Frame(LockEndsAtFrame - 1, Keys.W);

        Assert.IsNull(harness.NextMapPosition, "Movement would run before the windup resolves.");
    }

    [TestMethod]
    public void AHeldKey_StepsDuringTheActionLock_AndWaitsForTheMovementCooldown()
    {
        var harness = Build();
        MovementCooldown.StartStep(MovementsOf(harness), PlayerEntityId, now: 0, stepFrames: 20);

        harness.Frame(1, Keys.W);
        harness.Frame(18, Keys.W);
        Assert.IsNull(harness.NextMapPosition);

        harness.Frame(19, Keys.W);
        Assert.AreEqual(North, harness.NextMapPosition, "The action lock runs until 60 and isn't asked.");
    }

    [TestMethod]
    public void ActionThePlayerDoesNotHave_IsRefused()
    {
        var harness = Build(locked: false);

        Assert.IsFalse(harness.Buffer.QueueAction(Guid.NewGuid(), TestSelections.At(PlayerPosition)));
        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    public void ConfirmedAction_GoesBeforeAMoveTappedBeforeIt()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.Frame(51);
        harness.ConfirmSelfAction(55);
        harness.Frame(LockEndsAtFrame);

        Assert.AreEqual(SelfActionId, harness.PendingActionId);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void ConfirmedAction_WithdrawsAStepMovementSystemHasNotTakenYet()
    {
        var harness = Build(locked: false);

        harness.Frame(10, Keys.W);
        Assert.AreEqual(North, harness.NextMapPosition);

        harness.ConfirmSelfAction(11);

        Assert.AreEqual(SelfActionId, harness.PendingActionId);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void MoveTappedWhileAnActionWaits_DropsNothing_AndGoesAfterIt()
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);
        harness.Frame(55, Keys.W);
        harness.Frame(56);
        harness.Frame(LockEndsAtFrame);
        Assert.AreEqual(SelfActionId, harness.PendingActionId);
        Assert.IsNull(harness.NextMapPosition);

        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        harness.Frame(LockEndsAtFrame + 1);
        Assert.AreEqual(North, harness.NextMapPosition);
    }

    [TestMethod]
    public void AStep_IsWrittenBesideAPendingFreeCastUse_ButNotBesideADodge()
    {
        var harness = Build(locked: false);
        var freeCastPotion = TestContent.Item(BuiltInItemIds.HealthPotion);
        freeCastPotion = freeCastPotion with { Activator = (PotionActivator)freeCastPotion.Activator! with { Timing = new ActionTiming(ActionTimingCategory.FreeCast) } };
        var stackInstanceId = InventoryActions.AddItemWithOverride(harness.ComponentManager, PlayerEntityId, freeCastPotion, quantity: 1);
        harness.Clock.Advance(10);
        Assert.IsTrue(harness.Buffer.QueueItemActivation(stackInstanceId, TestSelections.At(PlayerPosition)));

        harness.Frame(10, Keys.W);
        Assert.IsTrue(harness.HasPendingItemActivation);
        Assert.AreEqual(North, harness.NextMapPosition, "Both go on the next frame.");

        Assert.IsTrue(harness.Buffer.QueueItemActivation(stackInstanceId, TestSelections.At(PlayerPosition)));
        Assert.AreEqual(North, harness.NextMapPosition, "Nor does the use take back a step already written.");

        harness.DodgeEast(10);
        Assert.IsNull(harness.NextMapPosition);
        harness.Frame(10, Keys.W);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void HeldKey_DoesNotReplaceAnActionPressedAfterIt()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.ConfirmSelfAction(55);
        harness.Frame(56, Keys.W);
        harness.Frame(LockEndsAtFrame, Keys.W);
        harness.Frame(LockEndsAtFrame + 1, Keys.W);

        Assert.AreEqual(SelfActionId, harness.PendingActionId);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void HeldKey_StepsWhileABufferedActionWaitsOnItsCooldown_UntilItIsDue()
    {
        var harness = Build(locked: false);
        harness.Frame(9, Keys.W);
        using (var takenStep = harness.ComponentManager.GetPackedPool<MovementComponent>().Write(PlayerEntityId))
        {
            takenStep.Value.NextMapPosition = null;
        }

        harness.Clock.Advance(10);
        harness.Actions.SetCooldown(PlayerEntityId, SelfActionId, 5, now: 10);
        Assert.IsTrue(harness.Buffer.QueueAction(SelfActionId, TestSelections.At(PlayerPosition)));

        harness.Frame(11, Keys.W);
        Assert.AreEqual(North, harness.NextMapPosition);

        harness.Frame(14, Keys.W);
        Assert.AreEqual(SelfActionId, harness.PendingActionId);
        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void ItemActivation_FollowsTheSameRules_AndReplacesABufferedAction()
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);
        harness.Clock.Advance(55);
        harness.Buffer.QueueItemActivation(harness.PotionStackInstanceId, TestSelections.At(PlayerPosition));
        harness.Frame(LockEndsAtFrame - 2);
        Assert.IsFalse(harness.HasPendingItemActivation);

        harness.Frame(LockEndsAtFrame);

        Assert.IsTrue(harness.HasPendingItemActivation);
        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    public void FreeCastAction_IsWrittenAtOnceDuringTheLock_AndDropsTheBufferedMove()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.Frame(51);
        harness.DodgeEast(52);
        Assert.AreEqual(BuiltInActionIds.Dodge, harness.PendingActionId);

        harness.Frame(LockEndsAtFrame);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void Cancel_DropsTheBufferedCommand_AndReportsNothingLeftOnceItIsGone()
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);

        Assert.IsTrue(harness.ActionTargeting.CancelArmedOrPendingAction());
        Assert.IsFalse(harness.ActionTargeting.CancelArmedOrPendingAction());

        harness.Frame(LockEndsAtFrame);
        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    [DataRow(InterruptionCause.Stagger)]
    [DataRow(InterruptionCause.HeldInPlace)]
    public void AnInterruption_DropsTheBufferedAction(InterruptionCause cause)
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);
        harness.EventBus.Publish(new EntityInterruptedEvent(PlayerEntityId, ActionSource.AI, cause));
        harness.Frame(LockEndsAtFrame);

        Assert.IsFalse(harness.HasPendingAction);
    }

    [TestMethod]
    public void Stagger_DropsTheBufferedMove()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.Frame(51);
        harness.EventBus.Publish(new EntityInterruptedEvent(PlayerEntityId, ActionSource.AI, InterruptionCause.Stagger));
        harness.Frame(LockEndsAtFrame);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void Stagger_DoesNotCancelHeldMovement()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.EventBus.Publish(new EntityInterruptedEvent(PlayerEntityId, ActionSource.AI, InterruptionCause.Stagger));
        harness.Frame(55, Keys.W);
        harness.Frame(LockEndsAtFrame, Keys.W);

        Assert.AreEqual(North, harness.NextMapPosition);
    }

    [TestMethod]
    public void StaggerOfAnotherEntity_LeavesThePlayersBufferAlone()
    {
        var harness = Build();

        harness.ConfirmSelfAction(50);
        harness.EventBus.Publish(new EntityInterruptedEvent(PlayerEntityId + 1, ActionSource.AI, InterruptionCause.Stagger));
        harness.Frame(LockEndsAtFrame);

        Assert.AreEqual(SelfActionId, harness.PendingActionId);
    }

    [TestMethod]
    public void Stagger_KeepsAStepWaitingOnADodgeAlreadyConfirmed()
    {
        var harness = Build();
        harness.Clock.Advance(50);
        harness.ActionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.F, Keys.D), new KeyboardState());

        harness.EventBus.Publish(new EntityInterruptedEvent(PlayerEntityId, ActionSource.AI, InterruptionCause.Stagger));
        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        harness.EventBus.Publish(new ActivationUsedEvent(PlayerEntityId, ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));

        Assert.AreEqual(new Vector3Int(6, 5, 0), harness.NextMapPosition);
    }

    [TestMethod]
    public void DodgeStep_IsTakenFromWhereThePlayerStandsWhenItActivates()
    {
        var harness = Build();
        harness.Clock.Advance(50);
        harness.ActionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.F, Keys.D), new KeyboardState());

        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, new TransformComponent(North, new Vector2Byte(1, 1)));
        harness.EventBus.Publish(new ActivationUsedEvent(PlayerEntityId, ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));

        Assert.AreEqual(new Vector3Int(6, 4, 0), harness.NextMapPosition);
    }

    [TestMethod]
    public void HeldInPlace_ADodgeTakesNoStep_WhateverMovementKeysAreHeld()
    {
        var harness = Build();
        harness.Clock.Advance(50);
        var startedAt = harness.NextMapPosition;
        ActionLockGate.HoldInPlace(harness.ComponentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, now: 50, framesToHold: 300);

        harness.ActionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.F, Keys.D), new KeyboardState());
        Assert.IsFalse(harness.Buffer.CanStepToward(new Vector3Int(1, 0, 0)));

        harness.EventBus.Publish(new ActivationUsedEvent(PlayerEntityId, ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));
        Assert.AreEqual(startedAt, harness.NextMapPosition, "A dodge used while held stays where it is.");
    }
}
