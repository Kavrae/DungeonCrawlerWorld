using Engine.Math;

namespace Cadence.Tests.EngineTests.Math;

[TestClass]
public sealed class RandomSeedTests
{
    [TestMethod]
    public void TheSeedGiven_ComesBeforeTheSaves_AndEitherBeforeANewOne()
    {
        Assert.AreEqual(1, RandomSeed.Choose(RandomSeed.ParseGiven(["--seed=1"]), saved: 2));
        Assert.AreEqual(2, RandomSeed.Choose(RandomSeed.ParseGiven([]), saved: 2));
        Assert.HasCount(2, Enumerable.Range(0, 20).Select(static _ => RandomSeed.Choose(given: null, saved: null)).Distinct().Take(2));
    }
}
