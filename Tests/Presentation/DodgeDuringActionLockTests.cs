using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Menus;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>A Dodge confirmed while a step's action lock is still counting down, driven through the real input path and the real bootstrapped systems.</summary>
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

        public bool IsLocked => ActionLockGate.IsBlocked(Ecs.ComponentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, _frame);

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
            while (IsLocked);
        }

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
            new InventoryView(components, result.Catalogs.ItemCatalog),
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
    public void MoveThenDirectionalDodge_OnConsecutiveFrames_TakesBothStepsWithoutWaitingForTheLock()
    {
        var harness = Build();
        harness.WaitUntilFree();

        harness.Frame(() => harness.Move(Keys.W));
        Assert.AreEqual(North, harness.Position, "Precondition: the ordinary step was taken.");
        Assert.IsTrue(harness.IsLocked, "Precondition: the ordinary step started the action lock.");

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();

        Assert.AreEqual(NorthEast, harness.Position, "The Dodge's step must not wait for the lock the ordinary step started.");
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
    public void DirectionalDodge_AgainDuringTheFirstDodgesLock_DoesNotStep()
    {
        var harness = Build();
        harness.WaitUntilFree();

        harness.Frame(() => harness.Move(Keys.W));
        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();
        Assert.AreEqual(NorthEast, harness.Position, "Precondition: the first Dodge stepped.");
        Assert.IsTrue(harness.IsLocked, "Precondition: the Dodge's step started a lock of its own.");

        harness.Frame(() => harness.DirectionalDodge(Keys.D));
        harness.Frame();

        Assert.AreEqual(NorthEast, harness.Position, "Dodge's cooldown, as long as the action lock, must stop it being used as faster movement.");
        Assert.IsTrue(harness.IsLocked);
    }

    [TestMethod]
    public void DirectionalDodge_OnceTheFirstDodgesLockEnds_StepsAgain()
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

        Assert.AreEqual(TwoEastOfNorth, harness.Position, "Dodge's cooldown is no longer than the action lock, so it is ready again once the lock ends.");
    }
}
