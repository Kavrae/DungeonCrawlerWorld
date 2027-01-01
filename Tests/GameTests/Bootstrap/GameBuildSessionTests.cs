using Engine.Diagnostics;
using Engine.ECS.Context;
using Engine.Math;
using Game.Bootstrap;
using Game.World;

namespace Tests.GameTests.Bootstrap;

[TestClass]
[DoNotParallelize]
public sealed class GameBuildSessionTests
{
    private sealed class StartedSessions : ISimulationSessionListener
    {
        public int Count { get; private set; }

        public void SessionStarted(EcsContext session) => Count++;

        public void SessionEnding(EcsContext session)
        {
        }
    }

    [TestMethod]
    public void AGameBuild_BeginsNoSession()
    {
        var started = new StartedSessions();
        using var sessionSubscription = EngineHooks.Sessions.Subscribe(started);

        using var ecsContext = GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(40, 40, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50).EcsContext;

        Assert.AreEqual(0, started.Count);
    }
}
