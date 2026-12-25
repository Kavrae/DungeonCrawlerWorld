using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Menus;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>A Dodge confirmed while a step's movement cooldown is still counting down, driven through the real input path and the real bootstrapped systems.</summary>
[TestClass]
public sealed class DodgeDuringActionLockTests
{
    private static readonly Vector3Int Start = new(10, 10, (int)MapLayer.Ground);
    private static readonly Vector3Int North = new(10, 9, (int)MapLayer.Ground);
    private static readonly Vector3Int NorthEast = new(11, 9, (int)MapLayer.Ground);
    private static readonly Vector3Int TwoEastOfNorth = new(12, 9, (int)MapLayer.Ground);

    private sealed class Harness
    {
        public required EcsContext Ecs { get; init; }
        public required int PlayerEntityId { get; init; }
        public required PlayerMovementController Movement { get; init; }
        public required ActionTargetingController ActionTargeting { get; init; }

        private long _frame;

        public required IEntityStepView Steps { get; init; }

        public bool HasStepped
        {
            get
            {
                foreach (var move in Steps.LastFrameMoves)
                {
                    if (move.EntityId == PlayerEntityId)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public Vector3Int Position => Ecs.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position;

        public int CooldownFramesRemaining => MovementCooldown.FramesRemaining(Ecs.ComponentManager.GetPackedPool<MovementComponent>(), PlayerEntityId, _frame);

        public bool IsActionLocked => ActionLockGate.IsBlocked(Ecs.ComponentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, _frame);

        public void Frame(Action? input = null)
        {
            input?.Invoke();
            _frame++;
            Ecs.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, IsRunningSlowly: false, FrameCount: _frame));
        }

        public void WaitUntilFree()
        {
            do
            {
                Frame();
            }
            while (IsActionLocked || CooldownFramesRemaining > 0);
        }

        /// <summary>One frame with key held down since before it.</summary>
        public void Hold(Keys key) => Frame(() => Movement.HandleInput(new KeyboardState(key), new KeyboardState(key), new HashSet<Keys>()));

        public void Move(Keys key) =>
            Movement.HandleInput(new KeyboardState(key), new KeyboardState(), new HashSet<Keys>());

        public void DirectionalDodge(Keys key)
        {
            ActionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.F, key), new KeyboardState());
        }
    }

    private static Harness Build()
    {
        var map = new Map(new Vector3Int(40, 40, 3));
        var result = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50);
        var world = result.World;
        var ecs = result.EcsContext;
        var components = ecs.ComponentManager;
        result.Internals.ProcessingTierResolver.SetReferencePosition(Start);

        var playerEntityId = ecs.EntityManager.CreateEntity();
        result.Internals.ProcessingTierResolver.PinLocalAndNotify(playerEntityId);
        result.Internals.Factory.Spawn(SpawnRequest.At(result.Catalogs.Definitions.GetId(Player.Id), Start) with { Seed = 1, ReservedEntityId = playerEntityId });
        world.PlayerEntityId = playerEntityId;

        var clock = ecs.SystemManager.Clock;
        var playerCommands = new PlayerCommands(
            world,
            components.GetDirectPool<TransformComponent>(),
            components.GetPackedPool<MovementComponent>(),
            components.GetPackedPool<ActionLockComponent>(),
            components.GetPackedPool<PendingActionActivationComponent>(),
            components.GetPackedPool<PendingItemActivationComponent>(),
            components.GetPackedPool<PendingWindupComponent>(),
            components.GetMultiPool<InventoryItemStackComponent>(),
            result.Catalogs.ItemCatalog,
            clock,
            EntityActions.For(components, result.Catalogs.ActionCatalog, result.Catalogs.Definitions),
            TestActionStateViews.TargetResolution(components, world, world.EntityKeys),
            ecs.EventBus);

        var camera = TestMapCameras.Over(world);
        var actionTargeting = new ActionTargetingController(
            world,
            new MapViewState(),
            camera,
            new UiLayerStack(),
            result.Catalogs.ItemCatalog,
            new TransformView(components),
            new HotkeyBindingView(components),
            new InventoryView(components, result.Catalogs.ItemCatalog, world),
            new ActionStateView(components, EntityActions.For(components, result.Catalogs.ActionCatalog, result.Catalogs.Definitions), result.Catalogs.ItemCatalog, localTierRoster: null, TestActionStateViews.EffectServicesOver(components)),
            result.Views.TargetingView,
            playerCommands,
            simulationClock: clock, dropPlacement: new TestPlayerItemDrops(), menuCommands: new MenuCommandCatalog());

        return new Harness
        {
            Ecs = ecs,
            PlayerEntityId = playerEntityId,
            Steps = result.Views.EntityStepView,
            Movement = new PlayerMovementController(playerCommands, playerWalk: null, camera),
            ActionTargeting = actionTargeting,
        };
    }

    [TestMethod]
    public void MoveThenDirectionalDodge_OnConsecutiveFrames_TakesBothStepsWithoutWaitingForTheCooldown_AndOwesForBoth()
    {
        var harness = Build();
        harness.WaitUntilFree();

        harness.Frame(() => harness.Move(Keys.W));
        Assert.AreEqual(North, harness.Position, "Precondition: the ordinary step was taken.");
        var stepFrames = harness.CooldownFramesRemaining;
        Assert.IsGreaterThan(0, stepFrames, "Precondition: the ordinary step started its cooldown.");
        Assert.IsFalse(harness.IsActionLocked, "A step sets no action lock.");

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();

        Assert.AreEqual(NorthEast, harness.Position, "The Dodge's step must not wait for the cooldown the ordinary step started.");
        Assert.AreEqual(2 * stepFrames - 2, harness.CooldownFramesRemaining, "Two frames later, both steps are still owed: a dodge is never faster than walking.");
        Assert.IsTrue(harness.Ecs.ComponentManager.GetPackedPool<DodgingComponent>().Has(harness.PlayerEntityId));
    }

    [TestMethod]
    public void OnlyTheDodgesOwnStep_IsADodgeStep_NotOneBeforeItOrLaterInItsWindow()
    {
        var harness = Build();
        harness.WaitUntilFree();
        harness.Frame(() => harness.Move(Keys.W));
        Assert.IsTrue(harness.HasStepped);
        Assert.IsFalse(harness.Steps.IsDodgeStep(harness.PlayerEntityId));

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        if (!harness.HasStepped)
        {
            harness.Frame();
        }

        Assert.IsTrue(harness.HasStepped);
        Assert.IsTrue(harness.Steps.IsDodgeStep(harness.PlayerEntityId));

        harness.WaitUntilFree();
        harness.Frame(() => harness.Move(Keys.D));
        Assert.IsTrue(harness.HasStepped);
        Assert.IsFalse(harness.Steps.IsDodgeStep(harness.PlayerEntityId));
    }

    [TestMethod]
    public void DirectionalDodge_AgainDuringTheFirstDodgesCooldown_DoesNotStep()
    {
        var harness = Build();
        harness.WaitUntilFree();

        harness.Frame(() => harness.Move(Keys.W));
        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();
        Assert.AreEqual(NorthEast, harness.Position, "Precondition: the first Dodge stepped.");

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();

        Assert.AreEqual(NorthEast, harness.Position, "A dodge waits for the one before it, so it can't be used as faster movement.");
    }

    [TestMethod]
    public void DirectionalDodge_OnceTheFirstDodgesCooldownEnds_StepsAgain()
    {
        var harness = Build();
        harness.WaitUntilFree();

        harness.Frame(() => harness.Move(Keys.W));
        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();
        Assert.AreEqual(NorthEast, harness.Position, "Precondition: the first Dodge stepped.");

        harness.WaitUntilFree();
        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();

        Assert.AreEqual(TwoEastOfNorth, harness.Position, "Ready again the frame the player could have walked on.");
    }

    [TestMethod]
    public void HoldingADirection_StepsAgainOnTheFrameEachStepEnds()
    {
        var harness = Build();
        harness.WaitUntilFree();
        harness.Hold(Keys.D);
        while (!harness.HasStepped)
        {
            harness.Hold(Keys.D);
        }

        for (var step = 0; step < 5; step++)
        {
            var stepFrames = harness.CooldownFramesRemaining;
            for (var frame = 1; frame < stepFrames; frame++)
            {
                harness.Hold(Keys.D);
                Assert.IsFalse(harness.HasStepped, $"Step {step}, frame {frame} of {stepFrames}.");
            }

            harness.Hold(Keys.D);
            Assert.IsTrue(harness.HasStepped, $"Step {step}: no frame is lost before the next.");
        }
    }

    [TestMethod]
    public void ADodgesOwnStep_IsTimedWithoutWhatItOwes()
    {
        var harness = Build();
        harness.WaitUntilFree();
        harness.Frame(() => harness.Move(Keys.W));
        var stepFrames = harness.CooldownFramesRemaining;
        Assert.AreEqual(stepFrames, harness.Steps.StepFramesRemaining(harness.PlayerEntityId));

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        if (!harness.HasStepped)
        {
            harness.Frame();
        }

        Assert.AreEqual(stepFrames, harness.Steps.StepFramesOf(harness.Steps.LastFrameMoves[0]));
        Assert.AreEqual(0, harness.Steps.StepFramesRemaining(harness.PlayerEntityId), "The time a dodge owes isn't a step under way.");
    }

    [TestMethod]
    public void HoldingADirectionAndDodgingWheneverPossible_NeverOutpacesWalking()
    {
        var walker = Build();
        var dodger = Build();
        walker.WaitUntilFree();
        dodger.WaitUntilFree();

        for (var frame = 0; frame < 400; frame++)
        {
            walker.Frame(() => walker.Move(Keys.D));
            dodger.Frame(() =>
            {
                dodger.Move(Keys.D);
                dodger.DirectionalDodge(Keys.D);
            });
            Assert.IsLessThanOrEqualTo(walker.Position.X + 1, dodger.Position.X, $"Frame {frame}: a dodge is at most one step early.");
        }

        Assert.IsGreaterThan(Start.X + 5, walker.Position.X, "The walk covered ground.");
    }
}
