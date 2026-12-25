using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation;

[TestClass]
public sealed class PlayerMovementControllerTests
{
    private const int PlayerEntityId = 1;
    private const int StepEndsAtFrame = 60;
    private static readonly Vector3Int PlayerPosition = new(5, 5, 0);
    private static readonly Vector3Int North = new(5, 4, 0);
    private static readonly Vector3Int East = new(6, 5, 0);

    private static readonly HashSet<Keys> NoClaimedKeys = [];

    private sealed class Harness
    {
        public required PlayerMovementController Controller { get; init; }
        public required SimulationClock Clock { get; init; }
        public required ComponentManager ComponentManager { get; init; }
        public required TileMapCamera Camera { get; init; }

        private KeyboardState _previous;

        public Vector3Int? NextMapPosition => ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition;

        public void Frame(long frame, params Keys[] held)
        {
            Clock.Advance(frame);
            var current = new KeyboardState(held);
            Controller.HandleInput(current, _previous, NoClaimedKeys);
            _previous = current;
        }

        public void SetNextMapPosition(Vector3Int? next) =>
            ComponentManager.GetPackedPool<MovementComponent>().TrySet(PlayerEntityId, ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId) with { NextMapPosition = next });
    }

    private static Harness Build(Vector3Int? playerPosition = null, bool isStepping = true)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)));
        world.PlayerEntityId = PlayerEntityId;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));

        TestTransforms.Set(componentManager, PlayerEntityId, new TransformComponent(playerPosition ?? PlayerPosition, new Vector2Byte(1, 1)));
        componentManager.Merge(PlayerEntityId, new MovementComponent(null, null));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        if (isStepping)
        {
            MovementCooldown.StartStep(componentManager.GetPackedPool<MovementComponent>(), PlayerEntityId, now: 0, StepEndsAtFrame);
        }

        var clock = new SimulationClock();
        var playerCommands = new PlayerCommands(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetMultiPool<InventoryItemStackComponent>(),
            new Game.Modules.Inventory.ItemCatalog(),
            clock,
            TestActionStateViews.EntityActions(componentManager),
            TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys),
            new Engine.Events.EventBus());

        var camera = TestMapCameras.Over(world);
        return new Harness { Controller = new PlayerMovementController(playerCommands, playerWalk: null, camera), Clock = clock, ComponentManager = componentManager, Camera = camera };
    }

    [TestMethod]
    public void FreshPress_AfterTheProjectionChanged_StepsAsTheNewProjectionDoes()
    {
        var harness = Build(isStepping: false);
        harness.Camera.SetProjection(new TurnedStepsProjection(harness.Camera.Projection));

        harness.Frame(10, Keys.D);

        Assert.AreEqual(North, harness.NextMapPosition);
    }

    [TestMethod]
    public void FreshPress_WhileAtRest_WritesStepTheSameFrame()
    {
        var harness = Build(isStepping: false);

        harness.Frame(10, Keys.D);

        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void AKeyPressedWithControlHeld_MovesNothing_UntilItIsPressedAgain()
    {
        var harness = Build(isStepping: false);

        harness.Frame(10, Keys.LeftControl);
        harness.Frame(11, Keys.LeftControl, Keys.D);
        harness.Frame(12, Keys.LeftControl, Keys.D);
        harness.Frame(13, Keys.D);
        Assert.IsNull(harness.NextMapPosition);

        harness.Frame(14);
        harness.Frame(15, Keys.D);
        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void AKeyHeldBeforeControl_GoesOnWalking()
    {
        var harness = Build();

        harness.Frame(10, Keys.D);
        harness.Frame(30, Keys.LeftControl, Keys.D);
        harness.Frame(StepEndsAtFrame - 1, Keys.LeftControl, Keys.D);

        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void FreshPress_DuringAStep_WritesNothingUntilItEnds()
    {
        var harness = Build();

        harness.Frame(55, Keys.D);
        Assert.IsNull(harness.NextMapPosition);

        harness.Frame(StepEndsAtFrame);
        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void RedirectDuringAStep_ResolvesToTheNewestDirection()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.Frame(51);
        harness.Frame(55, Keys.D);
        harness.Frame(56);
        harness.Frame(StepEndsAtFrame);

        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void Tap_ExpiresAfterTheBufferWindow()
    {
        var harness = Build();
        var pressFrame = StepEndsAtFrame - PlayerCommands.ExpiryFrames;

        harness.Frame(pressFrame, Keys.D);
        harness.Frame(pressFrame + 1);
        harness.Frame(StepEndsAtFrame);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void Tap_StillLiveOnTheLastFrameOfTheWindow_Flushes()
    {
        var harness = Build();
        var pressFrame = StepEndsAtFrame - PlayerCommands.ExpiryFrames + 1;

        harness.Frame(pressFrame, Keys.D);
        harness.Frame(pressFrame + 1);
        harness.Frame(StepEndsAtFrame);

        Assert.AreEqual(East, harness.NextMapPosition);
    }

    [TestMethod]
    public void HeldKey_WritesItsStepForTheFrameTheLastOneEnds_EvenAfterItsPressExpired()
    {
        var harness = Build();

        harness.Frame(10, Keys.W);
        harness.Frame(30, Keys.W);
        harness.Frame(StepEndsAtFrame - 2, Keys.W);
        Assert.IsNull(harness.NextMapPosition);

        harness.Frame(StepEndsAtFrame - 1, Keys.W);
        Assert.AreEqual(North, harness.NextMapPosition);
    }

    [TestMethod]
    public void HeldKey_DoesNotOverwriteATapStillWaitingForMovementSystem()
    {
        var harness = Build();

        harness.Frame(50, Keys.W);
        harness.Frame(55, Keys.W, Keys.D);
        harness.Frame(56, Keys.W);
        harness.Frame(StepEndsAtFrame, Keys.W);
        harness.Frame(StepEndsAtFrame + 1, Keys.W);

        Assert.AreEqual(new Vector3Int(6, 4, 0), harness.NextMapPosition);
    }

    [TestMethod]
    public void BlockedNewestDirection_ClearsTheOlderStepInsteadOfFallingBack()
    {
        var edge = new Vector3Int(19, 5, 0);
        var harness = Build(playerPosition: edge, isStepping: false);
        harness.SetNextMapPosition(new Vector3Int(19, 4, 0));

        harness.Frame(10, Keys.D);

        Assert.IsNull(harness.NextMapPosition);
    }

    [TestMethod]
    public void OpposingFreshPress_CancelsTheBufferedStep()
    {
        var harness = Build();

        harness.Frame(50, Keys.D);
        harness.Frame(52, Keys.D, Keys.A);
        harness.Frame(StepEndsAtFrame);

        Assert.IsNull(harness.NextMapPosition);
    }
}

/// <summary>A projection that lays tiles out as another does but turns every screen direction a quarter anticlockwise, so Right steps up the grid.</summary>
internal sealed class TurnedStepsProjection(ITileProjection layout) : ITileProjection
{
    public SpriteReachBox ReachBox => layout.ReachBox;

    public SpritePlacementRules PlacementRules => layout.PlacementRules;

    public int WholePixelScaleStep => layout.WholePixelScaleStep;

    public bool UprightSpritesFillTheirGround => layout.UprightSpritesFillTheirGround;

    public TileWallStyle WallStyle => layout.WallStyle;

    public float DepthOf(TileGround ground) => layout.DepthOf(ground);

    public bool IsInFrontOf(TileGround front, TileGround behind) => layout.IsInFrontOf(front, behind);

    public SpritePlacementFrame PlacementFrameFor(Point footprintTiles) => layout.PlacementFrameFor(footprintTiles);

    public TileScreenTransform TransformFor(float tileScale) => layout.TransformFor(tileScale);

    public TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size) =>
        layout.FootprintOnScreen(transform, position, size);

    public void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region) =>
        layout.FillVisibleRegion(transform, viewSize, overscan, region);

    public int DrawBandOf(Point tile) => layout.DrawBandOf(tile);

    public Point AnchorTileOf(Point position, Point size) => layout.AnchorTileOf(position, size);

    public (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles) =>
        layout.SpriteBoxOnScreen(footprint, footprintTiles, drawnTiles);

    public TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell) => layout.SubdivisionOnScreen(tile, divisions, cell);

    public void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget =>
        layout.FillGround(target, footprint, color, style);

    public Point GridStepFor(ScreenDirection direction) => layout.GridStepFor(direction switch
    {
        ScreenDirection.Right => ScreenDirection.Up,
        ScreenDirection.Up => ScreenDirection.Left,
        ScreenDirection.Left => ScreenDirection.Down,
        _ => ScreenDirection.Right,
    });

    public (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale) =>
        layout.ScrollLimitsFor(bounds, viewSize, tileScale);
}
