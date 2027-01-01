using Engine.Math;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Floors;
using Game.Modules.Core.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.World;

namespace Tests.GameTests.Bootstrap;

/// <summary>What starting a new game leaves in a session, and what it tells whoever was listening first.</summary>
[TestClass]
public sealed class NewGameStartTests
{
    private const int SessionSeed = 1;
    private const int FloorNumber = 4;

    private static GameSession Build(Map? map = null, bool withFloor = true) =>
        GameBootstrapper.Build(
            ValidatedMods.None,
            map ?? new Map(new MapBounds(0, 0, 200, 24, 3)),
            TestContent.Layers,
            SessionSeed,
            initialEntityCapacity: 1_000,
            initialComponentCapacity: 100,
            crawlerNumbers: new UniqueNumberAllocator(1, 1, 24),
            floor: withFloor ? new SessionFloor(new NeighborhoodRecords(SessionSeed, FloorNumber)) : null);

    [TestMethod]
    public void Run_GivesThePlayerAndTheTradeOffersTheLowestIds()
    {
        var session = Build();

        var reserved = NewGameStart.Run(session, compactsHeap: false);

        Assert.AreEqual(0, session.World.PlayerEntityId);
        Assert.AreEqual(new ReservedEntityIds(1, 2), reserved);
        Assert.IsTrue(session.World.IsOnMap(session.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(0).Position));
    }

    [TestMethod]
    public void Run_LeavesEveryEntityInTheTierItsPositionGivesIt()
    {
        var session = Build();
        var resolver = session.Internals.ProcessingTierResolver;
        resolver.SetWindowCenter(0, 0);

        NewGameStart.Run(session, compactsHeap: false);

        var components = session.EcsContext.ComponentManager;
        var transforms = components.GetDirectPool<TransformComponent>();
        var tiers = components.GetDirectPool<ProcessingTierComponent>();
        var reference = resolver.ReferencePosition!.Value;
        var tiersSeen = new HashSet<ProcessingTierLevel>();
        for (var entityId = 0; entityId < transforms.Capacity; entityId++)
        {
            if (transforms.TryGetReadonly(entityId, out var transform) && session.World.IsOnMap(transform.Position))
            {
                Assert.IsTrue(tiers.TryGetReadonly(entityId, out var tier), $"Entity {entityId} has a tier.");
                Assert.AreEqual(ProcessingTierResolver.ComputeTier(transform.Position, reference, 0, 0, tier.Tier), tier.Tier, $"Entity {entityId} at {transform.Position}.");
                tiersSeen.Add(tier.Tier);
            }
        }

        Assert.IsGreaterThan(1, tiersSeen.Count, "The map is wide enough to hold more than one tier.");
    }

    [TestMethod]
    public void Run_TellsAListenerOfThePlayersSpawnAndOfTheFloorOnce()
    {
        var session = Build();
        var playerMoves = new List<EntityMovedEvent>();
        var floorsEntered = new List<int>();
        var dungeonEntries = new List<int>();
        session.EcsContext.EventBus.Subscribe<EntityMovedEvent>(moved => playerMoves.Add(moved));
        session.EcsContext.EventBus.Subscribe<FloorEnteredEvent>(entered => floorsEntered.Add(entered.FloorNumber));
        session.EcsContext.EventBus.Subscribe<EnteredDungeonEvent>(_ => dungeonEntries.Add(session.World.PlayerEntityId));

        NewGameStart.Run(session, compactsHeap: false);

        Assert.HasCount(1, playerMoves);
        Assert.AreEqual(session.World.PlayerEntityId, playerMoves[0].EntityId);
        CollectionAssert.AreEqual(new[] { FloorNumber }, floorsEntered);
        CollectionAssert.AreEqual(new[] { session.World.PlayerEntityId }, dungeonEntries, "The player is known by the time they enter.");
        Assert.AreEqual(FloorNumber, session.Internals.FloorProgress.CurrentFloor);
    }

    [TestMethod]
    public void Run_WithNoFloor_IsRefusedAndMakesNothing()
    {
        var session = Build(withFloor: false);

        Assert.ThrowsExactly<InvalidOperationException>(() => NewGameStart.Run(session, compactsHeap: false));
        Assert.AreEqual(0, session.EcsContext.EntityManager.LivingEntityCount);
    }

    [TestMethod]
    public void CentreWindowOn_SetsAWindowOnlyOnAMapThatStreams()
    {
        var position = new Vector3Int(-Neighborhoods.SizeTiles + 5, Neighborhoods.SizeTiles + 5, 1);
        var streaming = Build(Map.Unbounded(3));
        var bounded = Build();

        NewGameStart.CentreWindowOn(streaming, position);
        NewGameStart.CentreWindowOn(bounded, position);

        Assert.AreEqual(((int CellX, int CellY)?)(-1, 1), streaming.Internals.ProcessingTierResolver.WindowCenter);
        Assert.IsNull(bounded.Internals.ProcessingTierResolver.WindowCenter);
        Assert.AreEqual(position, bounded.Internals.ProcessingTierResolver.ReferencePosition);
    }
}
