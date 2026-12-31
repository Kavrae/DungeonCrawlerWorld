using Engine.Math;
using Microsoft.Xna.Framework;
using Presentation.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class DodgeFootprintTests
{
    private static readonly Vector3Int FootprintPosition = new(5, 5, 0);
    private static readonly Vector2Byte HugeFootprint = new(3, 3);
    private static readonly Vector2Byte LargeFootprint = new(2, 2);

    [TestMethod]
    [DataRow(8, 6, 1, 0)]
    [DataRow(5, 4, 0, -1)]
    [DataRow(4, 7, -1, 0)]
    [DataRow(7, 8, 0, 1)]
    [DataRow(4, 4, -1, -1)]
    [DataRow(8, 8, 1, 1)]
    public void StepDirection_TileOutsideAHugeFootprint_StepsOneTileTowardIt(int tileX, int tileY, int stepX, int stepY) =>
        Assert.AreEqual(new Vector3Int(stepX, stepY, 0), DodgeFootprint.StepDirection(new Vector3Int(tileX, tileY, 0), FootprintPosition, HugeFootprint));

    [TestMethod]
    [DataRow(5, 5)]
    [DataRow(6, 6)]
    [DataRow(7, 7)]
    public void StepDirection_TileInsideTheFootprint_IsADodgeInPlace(int tileX, int tileY) =>
        Assert.IsNull(DodgeFootprint.StepDirection(new Vector3Int(tileX, tileY, 0), FootprintPosition, HugeFootprint));

    [TestMethod]
    public void SideTile_HugeFootprint_IsTheMiddleOfEachSide()
    {
        Assert.AreEqual(new Vector3Int(6, 4, 0), DodgeFootprint.SideTile(new Vector3Int(0, -1, 0), FootprintPosition, HugeFootprint));
        Assert.AreEqual(new Vector3Int(6, 8, 0), DodgeFootprint.SideTile(new Vector3Int(0, 1, 0), FootprintPosition, HugeFootprint));
        Assert.AreEqual(new Vector3Int(4, 6, 0), DodgeFootprint.SideTile(new Vector3Int(-1, 0, 0), FootprintPosition, HugeFootprint));
        Assert.AreEqual(new Vector3Int(8, 6, 0), DodgeFootprint.SideTile(new Vector3Int(1, 0, 0), FootprintPosition, HugeFootprint));
    }

    [TestMethod]
    public void SideTile_EvenFootprint_IsTheFirstOfTheTwoMiddles()
    {
        Assert.AreEqual(new Vector3Int(5, 4, 0), DodgeFootprint.SideTile(new Vector3Int(0, -1, 0), FootprintPosition, LargeFootprint));
        Assert.AreEqual(new Vector3Int(7, 5, 0), DodgeFootprint.SideTile(new Vector3Int(1, 0, 0), FootprintPosition, LargeFootprint));
    }

    [TestMethod]
    public void EverySideTile_StepsInItsKeysDirection()
    {
        foreach (var footprint in new[] { new Vector2Byte(1, 1), LargeFootprint, HugeFootprint })
        {
            foreach (var (_, _, screenDirection) in MovementKeys.All)
            {
                var direction = ThreeQuarterTestView.Projection.StepOf(screenDirection);
                var sideTile = DodgeFootprint.SideTile(direction, FootprintPosition, footprint);
                Assert.AreEqual(direction, DodgeFootprint.StepDirection(sideTile, FootprintPosition, footprint));
            }
        }
    }

    [TestMethod]
    [DataRow(10, 1, 1, 0)]
    [DataRow(3, 1, 1, 0)]
    [DataRow(2, 1, 1, 1)]
    [DataRow(-1, -2, -1, -1)]
    [DataRow(-1, -3, 0, -1)]
    [DataRow(1, 1, 1, 1)]
    public void StepDirection_IsTheNearestInAngle_MeasuredFromTheFootprintsNearestTile(int tilesOutX, int tilesOutY, int stepX, int stepY)
    {
        foreach (var footprint in new[] { new Vector2Byte(1, 1), LargeFootprint, HugeFootprint })
        {
            var aimedTile = new Vector3Int(
                FootprintPosition.X + tilesOutX + (tilesOutX > 0 ? footprint.X - 1 : 0),
                FootprintPosition.Y + tilesOutY + (tilesOutY > 0 ? footprint.Y - 1 : 0),
                0);
            Assert.AreEqual(new Vector3Int(stepX, stepY, 0), DodgeFootprint.StepDirection(aimedTile, FootprintPosition, footprint));
        }
    }

    [TestMethod]
    [DataRow(6.4f, 9f, true)]
    [DataRow(6.6f, 9f, false)]
    [DataRow(6.5f, 9f, true)]
    public void LeansClockwise_ReadsThePointersSideOfTheLineFromTheFootprintsCentre(float pointerX, float pointerY, bool expected) =>
        Assert.AreEqual(expected, DodgeFootprint.LeansClockwise(new Vector2(pointerX, pointerY), new Vector3Int(0, 1, 0), FootprintPosition, HugeFootprint));
}
