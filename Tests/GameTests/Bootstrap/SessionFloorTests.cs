using Engine.Math;
using Engine.Tiles;
using Game.Admin;
using Game.Bootstrap;
using Game.Floors;
using Game.World;

namespace Tests.GameTests.Bootstrap;

/// <summary>What a session's build makes of the floor it is given, and of none.</summary>
[TestClass]
public sealed class SessionFloorTests
{
    private const int SessionSeed = 1;

    private static NeighborhoodRecords Records(int worldSeed = SessionSeed) => new(worldSeed, FloorBuilder.FirstFloorNumber);

    private static GameSession Build(SessionFloor? floor) =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new MapBounds(0, 0, 2 * Neighborhoods.SizeTiles, 24, 3)), TestContent.Layers, SessionSeed, initialEntityCapacity: 1_000, initialComponentCapacity: 100, crawlerNumbers: new UniqueNumberAllocator(1, 1, 24), floor: floor);

    private static bool HasStreamerGauges(GameSession session) =>
        session.EcsContext.Gauges.Gauges.Any(static gauge => gauge.GroupName == nameof(NeighborhoodStreamer));

    [TestMethod]
    public void WithNoFloor_TheSessionHasNoStreamerItsGaugesOrAdminTools()
    {
        var session = Build(floor: null);

        Assert.IsNull(session.Internals.Floor);
        Assert.IsFalse(HasStreamerGauges(session));
        Assert.ThrowsExactly<InvalidOperationException>(() => new AdminTools(session));
    }

    [TestMethod]
    public void WithAFloor_TheStreamerHasItsGaugesBudgetAndDelay()
    {
        var session = Build(new SessionFloor(Records()) { StreamingBudgetPerFrame = 7, StreamingStartDelayFrames = 3 });

        Assert.IsTrue(HasStreamerGauges(session));
        Assert.AreEqual(7, session.Internals.Floor!.Streamer.BudgetPerFrame);
        Assert.AreEqual(3, session.Internals.Floor.Streamer.StartDelayFrames);
    }

    [TestMethod]
    public void RecordsOfAnotherSeed_AreRefused() =>
        Assert.ThrowsExactly<ArgumentException>(() => Build(new SessionFloor(Records(worldSeed: SessionSeed + 1))));

    [TestMethod]
    public void PopulationAndTheStreamer_CountVisitsInTheSameRecords()
    {
        var records = Records();
        var session = Build(new SessionFloor(records));
        session.Internals.ProcessingTierResolver.SetReferencePosition(new Vector3Int(10, 5, 1));
        FloorBuilder.PopulateFloor(session.World, session.Internals.Floor!);
        Assert.IsTrue(records.TryGet(1, 0, out var record));
        Assert.AreEqual(1, record.PopulationCount);

        var streamer = session.Internals.Floor!.Streamer;
        Assert.IsTrue(streamer.TryRequestRegenerate(1, 0));
        for (var update = 0; streamer.IsBusy; update++)
        {
            Assert.IsLessThan(10_000, update, "The streamer never went idle.");
            streamer.Update(default, 0);
            session.Internals.MovedEntities.ClearFrame();
        }

        Assert.AreEqual(2, record.PopulationCount);
    }
}
