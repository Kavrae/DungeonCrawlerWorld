using Engine.Math;
using Game.Admin;
using Game.Bootstrap;
using Game.Floors;
using Game.World;

namespace Tests.Fixtures;

/// <summary>Builds real AdminTools, and small sessions that can have them.</summary>
internal static class TestAdminTools
{
    public static AdminTools Create() => new(BuildSession());

    /// <summary>A session over a 20x20 map, with the floor AdminTools needs.</summary>
    public static GameSession BuildSession(UniqueNumberAllocator? crawlerNumbers = null) =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(20, 20, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50, crawlerNumbers: crawlerNumbers, floor: new SessionFloor(new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber)));
}
