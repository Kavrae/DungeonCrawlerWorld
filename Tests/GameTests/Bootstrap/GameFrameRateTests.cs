using Engine.Utilities;

namespace Tests.GameTests.Bootstrap;

[TestClass]
public sealed class GameFrameRateTests
{
    [TestMethod]
    public void EngineTiming_RunsAtTheGamesRate() =>
        Assert.AreEqual(global::Game.GameFrameRate.FramesPerSecond, GameTiming.FramesPerSecond);
}
