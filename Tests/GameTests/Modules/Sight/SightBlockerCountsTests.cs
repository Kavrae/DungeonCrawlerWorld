using Engine.Tiles;
using Game.Modules.Sight;

namespace Tests.GameTests.Modules.Sight;

[TestClass]
public sealed class SightBlockerCountsTests
{
    private sealed class Walls(params (int X, int Y)[] tiles) : ISightBlockers
    {
        public int Version => 0;

        public bool BlocksSight(int x, int y, int layer) => tiles.Contains((x, y));
    }

    [TestMethod]
    public void ASquare_IsClear_OnlyWhenNoWallIsInIt_ItsCornersIncluded()
    {
        var counts = new SightBlockerCounts();
        counts.Count(new Walls((3, 4), (-6, -6)), -10, -10, 20, 20, 1);

        Assert.IsFalse(counts.IsClearAround(0, 1, 3), "a wall on its corner");
        Assert.IsTrue(counts.IsClearAround(0, 0, 3), "the wall a row past it");
        Assert.IsFalse(counts.IsClearAround(3, 4, 0));
        Assert.IsTrue(counts.IsClearAround(2, 4, 0));
        Assert.IsFalse(counts.IsClearAround(-5, -5, 1));
    }

    [TestMethod]
    public void ASquareNotAllCounted_IsNeverClear()
    {
        var counts = new SightBlockerCounts();
        counts.Count(new Walls(), -10, -10, 20, 20, 1);

        Assert.IsTrue(counts.IsClearAround(-7, 6, 3));
        Assert.IsFalse(counts.IsClearAround(-8, 0, 3));
        Assert.IsFalse(counts.IsClearAround(0, 7, 3));
    }

    [TestMethod]
    public void CountingAgain_ForgetsWhatWasCounted()
    {
        var counts = new SightBlockerCounts();
        counts.Count(new Walls((0, 0)), -10, -10, 20, 20, 1);
        counts.Count(new Walls((2, 2)), -5, -5, 10, 10, 1);

        Assert.IsTrue(counts.IsClearAround(0, 0, 1));
        Assert.IsFalse(counts.IsClearAround(1, 1, 1));
    }
}
