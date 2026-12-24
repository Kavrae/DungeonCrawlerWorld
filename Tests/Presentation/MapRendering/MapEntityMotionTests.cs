using Engine.Math;
using Game.Modules.Core.Components;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

public abstract class MapEntityMotionTests
{
    private const int Goblin = 7;

    private readonly TestEntitySteps _steps = new();
    private readonly TileMapCamera _camera;
    private readonly MapEntityMotion _motion;

    protected MapEntityMotionTests(ITileProjection projection)
    {
        _camera = new TileMapCamera(new MapViewTileArea(new FakeMapView()), projection, 64);
        _camera.Initialize(new Vector2(1280, 768));
        _camera.CenterOn(new Point(100, 100));
        _motion = new MapEntityMotion(_steps);
    }

    private void Advance(params EntityMovedEvent[] moves) => Advance(FullMapSight.Instance, moves);

    private void Advance(IMapSight sight, params EntityMovedEvent[] moves)
    {
        _steps.Advance(moves);
        _motion.Update(sight, _camera);
    }

    private Vector2 OffsetAt(int x, int y) => _motion.OffsetOf(Goblin, new Vector3Int(x, y, 0));

    [TestMethod]
    public void AStep_SlidesFromTheOldTile_AndArrivesAsTheNextStepMayStart()
    {
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 101, 100));
        var previous = -1f;
        for (var frame = 0; frame < 9; frame++)
        {
            var offset = OffsetAt(101, 100);
            Assert.IsGreaterThan(previous, offset.X);
            Assert.IsLessThan(0f, offset.X);
            Assert.AreEqual(0f, offset.Y);
            previous = offset.X;
            Advance();
        }

        Assert.AreEqual(Vector2.Zero, OffsetAt(101, 100));
        Assert.IsFalse(_motion.IsAnythingSliding);
    }

    [TestMethod]
    public void AChangeOfSizeThatShiftsTheTile_IsNotDrawnAsAStep()
    {
        Advance(TestEntitySteps.Move(Goblin, 101, 100, 100, 100) with { Size = new Vector2Byte(2, 2) });

        Assert.AreEqual(Vector2.Zero, OffsetAt(100, 100));
        Assert.IsFalse(_motion.IsAnythingSliding);
    }

    [TestMethod]
    [DataRow(30, 1, 0, DisplayName = "Straight")]
    [DataRow(42, 1, 1, DisplayName = "Diagonal")]
    [DataRow(240, 1, 0, DisplayName = "On badly wounded legs")]
    public void StepsTakenBackToBack_MoveTheSameAmountEveryFrame(int stepFrames, int columns, int rows)
    {
        _steps.StepFrames = stepFrames;
        var previousX = 100f;
        for (var step = 0; step < 3; step++)
        {
            var (fromX, fromY) = (100 + step * columns, 100 + step * rows);
            for (var frame = 0; frame < stepFrames; frame++)
            {
                Advance(frame == 0 ? [TestEntitySteps.Move(Goblin, fromX, fromY, fromX + columns, fromY + rows)] : []);
                var drawnX = fromX + columns + OffsetAt(fromX + columns, fromY + rows).X;
                Assert.AreEqual(1f / stepFrames, drawnX - previousX, 0.0001f, $"Step {step}, frame {frame}.");
                previousX = drawnX;
            }
        }
    }

    [TestMethod]
    [DataRow(4, DisplayName = "Sooner")]
    [DataRow(30, DisplayName = "Later")]
    [DataRow(200, DisplayName = "Much later")]
    public void AStepWhoseEndChanges_SlidesOnFromWhereItIsDrawn_AndEndsWithIt(int framesLeft)
    {
        _steps.StepFrames = 20;
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 101, 100));
        for (var frame = 0; frame < 9; frame++)
        {
            Advance();
        }

        var previous = OffsetAt(101, 100).X;
        _steps.StepEndsAtFrame[Goblin] = _steps.CurrentFrame + 1 + framesLeft;
        var perFrame = -previous / framesLeft;
        for (var frame = 0; frame < framesLeft; frame++)
        {
            Assert.IsTrue(_motion.IsAnythingSliding);
            Advance();
            Assert.AreEqual(perFrame, OffsetAt(101, 100).X - previous, 0.0001f);
            previous = OffsetAt(101, 100).X;
        }

        Assert.AreEqual(0f, previous, 0.0001f);
        Assert.IsFalse(_motion.IsAnythingSliding);
    }

    [TestMethod]
    public void ASlowWalkersDodge_IsTimedFromNoMoreThanTheMaximumStep()
    {
        _steps.StepFrames = 200;
        _steps.Dodging.Add(Goblin);
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 100, 101));
        for (var frame = 1; frame < MapEntityMotion.MaximumDodgeStepFrames / MapEntityMotion.DodgeSpeedup; frame++)
        {
            Assert.AreNotEqual(Vector2.Zero, OffsetAt(100, 101));
            Advance();
        }

        Assert.AreEqual(Vector2.Zero, OffsetAt(100, 101));
    }

    [TestMethod]
    [DataRow(100, 100, 100, 100, DisplayName = "A spawn")]
    [DataRow(100, 100, 102, 100, DisplayName = "Two tiles")]
    [DataRow(100, 100, 130, 90, DisplayName = "A teleport")]
    [DataRow(700, 700, 701, 700, DisplayName = "Far outside the view")]
    public void WhatIsNotAStepNearTheView_IsDrawnOnItsTileAtOnce(int fromX, int fromY, int toX, int toY)
    {
        Advance(TestEntitySteps.Move(Goblin, fromX, fromY, toX, toY));

        Assert.AreEqual(Vector2.Zero, OffsetAt(toX, toY));
    }

    [TestMethod]
    public void ADodge_SlidesInAFractionOfAStepsTime()
    {
        _steps.Dodging.Add(Goblin);
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 101, 100));

        var slidFrames = 1;
        while (OffsetAt(101, 100) != Vector2.Zero)
        {
            Assert.IsLessThan(0f, OffsetAt(101, 100).X);
            Advance();
            slidFrames++;
        }

        Assert.AreEqual((int)MathF.Ceiling(_steps.StepFrames / MapEntityMotion.DodgeSpeedup), slidFrames);
        Assert.IsGreaterThan(1, slidFrames);
    }

    [TestMethod]
    public void ADodgeMidSlide_SlidesOnFromWhereTheEntityIsDrawn()
    {
        Advance(TestEntitySteps.Move(Goblin, 99, 100, 100, 100));
        Advance();
        var drawnX = 100 + OffsetAt(100, 100).X;
        _steps.Dodging.Add(Goblin);

        Advance(TestEntitySteps.Move(Goblin, 100, 100, 100, 101));

        var offset = OffsetAt(100, 101);
        Assert.IsLessThan(0f, offset.X, "Still short of the column it was sliding to.");
        Assert.IsGreaterThan(drawnX, 100 + offset.X, "Never drawn further back than it was.");
        Assert.IsLessThan(0f, offset.Y);
        Assert.IsGreaterThan(-1f, offset.Y);
    }

    [TestMethod]
    public void AStepOutOfTheDark_DoesNotSlide()
    {
        var sight = new TestMapSight([], tile => tile.X >= 101);

        Advance(sight, TestEntitySteps.Move(Goblin, 100, 100, 101, 100));

        Assert.AreEqual(Vector2.Zero, OffsetAt(101, 100));
    }

    [TestMethod]
    public void WhilePaused_ASlideHoldsWhereItIs_ThenFinishes()
    {
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 101, 100));
        Advance();
        var held = OffsetAt(101, 100);

        for (var update = 0; update < 30; update++)
        {
            _motion.Update(FullMapSight.Instance, _camera);
        }

        Assert.AreEqual(held, OffsetAt(101, 100));
        Assert.IsFalse(_motion.HasSimulationAdvanced);
    }

    [TestMethod]
    public void AnEntityNoLongerOnTheTileItSlidTo_IsDrawnWhereItStands()
    {
        Advance(TestEntitySteps.Move(Goblin, 100, 100, 101, 100));

        Assert.AreEqual(Vector2.Zero, OffsetAt(140, 100));
    }
}

[TestClass]
public sealed class MapEntityMotionIsometricTests() : MapEntityMotionTests(new IsometricProjection());

[TestClass]
public sealed class MapEntityMotionThreeQuarterTests() : MapEntityMotionTests(new ThreeQuarterProjection());
