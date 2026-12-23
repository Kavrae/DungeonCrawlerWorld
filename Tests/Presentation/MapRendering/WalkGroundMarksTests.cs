using Engine.Math;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.Fixtures;

namespace Tests.Presentation.MapRendering;

[TestClass]
[DoNotParallelize]
public sealed class WalkGroundMarksTests
{
    private const int Ground = 1;

    [TestMethod]
    public void AWalk_IsALineThroughEachStepsCentre_ThenAnOutlineAroundWhereItEnds()
    {
        var harness = TestMapWindows.Create(40, 40, 3, new Vector3Int(10, 10, Ground));

        StartStepUnderWay(harness);
        Assert.IsTrue(harness.PlayerMovement.WalkTo(new Vector3Int(14, 10, Ground)));
        var marks = Collect(harness);

        var expected = new List<MapGroundMark>();
        for (var x = 10; x < 14; x++)
        {
            expected.Add(MapGroundMark.Line(new Point(x, 10), new Point(x + 1, 10), new Vector2Byte(1, 1), marks[0].Color));
        }

        expected.Add(MapGroundMark.Outline(new Point(14, 10), new Vector2Byte(1, 1), marks[^1].Color));
        CollectionAssert.AreEqual(expected, marks);
    }

    [TestMethod]
    public void A3x3Walk_JoinsTheCentresOfItsFootprints_AndOutlinesTheWholeFootprintItEndsOn()
    {
        var walkerSize = new Vector2Byte(3, 3);
        var harness = TestMapWindows.Create(40, 40, 3, new Vector3Int(10, 10, Ground), playerSize: walkerSize);

        Assert.IsTrue(harness.PlayerMovement.WalkTo(new Vector3Int(15, 11, Ground)));
        var marks = Collect(harness);

        var lines = marks.Where(static mark => mark.Shape == MapGroundMarkShape.Line).ToList();
        Assert.IsNotEmpty(lines);
        Assert.AreEqual(new Point(10, 10), lines[0].Position, "The line starts from the player's own footprint.");
        Assert.IsTrue(lines.All(line => line.Size == walkerSize), "Every step's footprint is the player's.");
        for (var index = 1; index < lines.Count; index++)
        {
            Assert.AreEqual(lines[index - 1].LineEnd, lines[index].Position, $"Line {index} starts where the one before it ends.");
        }

        var outline = marks.Single(static mark => mark.Shape == MapGroundMarkShape.Outline);
        Assert.AreEqual(lines[^1].LineEnd, outline.Position, "The outline is around the footprint the line ends on.");
        Assert.AreEqual(walkerSize, outline.Size);
        Assert.IsTrue(outline.Position.X <= 15 && 15 < outline.Position.X + 3 && outline.Position.Y <= 11 && 11 < outline.Position.Y + 3, "The end footprint covers the clicked tile.");
        Assert.AreEqual(new Vector2(outline.Position.X + 1.5f, outline.Position.Y + 1.5f), MapGroundMark.FootprintCentre(outline.Position, outline.Size));
    }

    [TestMethod]
    public void IntoTheDark_TheLineGoesOn_AtHalfStrength_FromTheFirstSegmentWithAnUnexploredEnd()
    {
        var harness = TestMapWindows.Create(40, 40, 3, new Vector3Int(10, 10, Ground), sight: new TestMapSight([TestMapWindows.PlayerEntityId], static tile => tile.X <= 12));

        StartStepUnderWay(harness);
        Assert.IsTrue(harness.PlayerMovement.WalkTo(new Vector3Int(16, 10, Ground)));
        var marks = Collect(harness);

        var lines = marks.Where(static mark => mark.Shape == MapGroundMarkShape.Line).ToList();
        CollectionAssert.AreEqual(
            Enumerable.Range(10, 6).Select(static x => (new Point(x, 10), new Point(x + 1, 10))).ToArray(),
            lines.Select(static line => (line.Position, line.LineEnd)).ToArray(),
            "The line runs the whole way, into the dark too.");

        var seen = lines[0].Color;
        Assert.AreEqual(seen, lines[1].Color, "Both ends explored: full strength.");
        var guessed = seen * 0.5f;
        Assert.IsTrue(lines.Skip(2).All(line => line.Color == guessed), "From the segment that ends on the first unexplored tile on, half strength.");

        var outline = marks.Single(static mark => mark.Shape == MapGroundMarkShape.Outline);
        Assert.AreEqual(new Point(16, 10), outline.Position);
        Assert.AreEqual(127.5, outline.Color.A, 1.0, "The outline around an unexplored end is at half strength.");
    }

    [TestMethod]
    public void OnAnotherLayer_OrWithNoWalk_NothingIsMarked()
    {
        var harness = TestMapWindows.Create(40, 40, 3, new Vector3Int(10, 10, Ground));
        Assert.IsEmpty(Collect(harness), "No walk, no marks.");

        Assert.IsTrue(harness.PlayerMovement.WalkTo(new Vector3Int(14, 10, Ground)));
        harness.MapViewState.CurrentMapLayer = Ground + 1;
        Assert.IsEmpty(Collect(harness), "Nothing is drawn on a layer the walk isn't on.");
    }

    /// <summary>Holds the walk's first step back, so all of it is still ahead.</summary>
    private static void StartStepUnderWay(TestMapWindows.MapWindowHarness harness) =>
        MovementCooldown.StartStep(harness.ComponentManager.GetPackedPool<MovementComponent>(), TestMapWindows.PlayerEntityId, now: 0, stepFrames: 30);

    private static List<MapGroundMark> Collect(TestMapWindows.MapWindowHarness harness)
    {
        var marks = new List<MapGroundMark>();
        harness.Overlay.CollectGroundMarks(marks);
        return marks;
    }
}
