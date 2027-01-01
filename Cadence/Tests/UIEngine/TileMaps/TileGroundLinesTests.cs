using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Cadence.Tests.UIEngine.TileMaps;

[TestClass]
public sealed class TileGroundLinesTests
{
    private const float Margin = 2f;

    private static readonly Vector2 ViewSize = new(100, 50);

    [TestMethod]
    [DataRow(10, 10, 90, 40, 10, 10, 90, 40, DisplayName = "Inside: unchanged")]
    [DataRow(-300, 25, 300, 25, -2, 25, 102, 25, DisplayName = "Crossing: cut at both sides")]
    [DataRow(300, 25, -300, 25, 102, 25, -2, 25, DisplayName = "Crossing backwards: keeps its direction")]
    [DataRow(50, 25, 50, 400, 50, 25, 50, 52, DisplayName = "Leaving: only its far end cut")]
    [DataRow(-52, -52, 148, 148, -2, -2, 52, 52, DisplayName = "Diagonal: cut along itself")]
    [DataRow(-10, 52, 110, 52, -2, 52, 102, 52, DisplayName = "Along the margin's edge: kept")]
    public void ALineThatReachesTheView_IsCutToIt(float startX, float startY, float endX, float endY, float cutStartX, float cutStartY, float cutEndX, float cutEndY)
    {
        var start = new Vector2(startX, startY);
        var end = new Vector2(endX, endY);

        Assert.IsTrue(TileGroundLines.TryCutToView(ref start, ref end, ViewSize, Margin));

        AssertNear(new Vector2(cutStartX, cutStartY), start);
        AssertNear(new Vector2(cutEndX, cutEndY), end);
    }

    [TestMethod]
    [DataRow(-50, 0, -10, 50, DisplayName = "Left of it")]
    [DataRow(0, 53, 100, 53, DisplayName = "Just below it")]
    [DataRow(90, -60, 200, 40, DisplayName = "Diagonally past its corner")]
    public void ALineThatMissesTheView_IsRefused(float startX, float startY, float endX, float endY)
    {
        var start = new Vector2(startX, startY);
        var end = new Vector2(endX, endY);

        Assert.IsFalse(TileGroundLines.TryCutToView(ref start, ref end, ViewSize, Margin));
    }

    private static void AssertNear(Vector2 expected, Vector2 actual) =>
        Assert.IsLessThan(0.01f, Vector2.Distance(expected, actual), $"Expected {expected}, was {actual}.");
}
