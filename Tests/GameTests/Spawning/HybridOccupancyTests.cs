using Engine.Math;
using Game.Blueprints.Objects;
using Game.Blueprints.Parts;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Spawning;

/// <summary>An entity with any non-blocking part never blocks, whichever part came first and whether it spawned with it or gained it.</summary>
[TestClass]
public sealed class HybridOccupancyTests
{
    private static readonly Vector3Int Tile = new(10, 10, (int)MapLayer.Ground);

    private static GameSession Session() =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(32, 32, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);

    private static int SpawnOnTile(GameSession session, ushort blueprintId) =>
        session.Internals.Factory.Spawn(SpawnRequest.At(blueprintId, Tile) with { Layer = MapLayer.Ground });

    private static void AssertSharesItsTile(GameSession session, int entityId)
    {
        Assert.IsFalse(session.World.IsBlocking(entityId));
        Assert.AreEqual(-1, session.World.GetEntityIdAt(Tile));
        Assert.IsTrue(session.World.GetOccupantEntityIdsAt(Tile).Contains(entityId));

        var other = SpawnOnTile(session, session.Catalogs.Definitions.GetId(Goblin.Id));
        Assert.AreEqual(other, session.World.GetEntityIdAt(Tile));
    }

    private static Guid RaceNamed(string name) => name switch
    {
        nameof(Ghost) => Ghost.Id,
        nameof(Rat) => Rat.Id,
        nameof(Fairy) => Fairy.Id,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [TestMethod]
    [DataRow(nameof(Ghost), nameof(Rat))]
    [DataRow(nameof(Rat), nameof(Ghost))]
    [DataRow(nameof(Ghost), nameof(Fairy))]
    [DataRow(nameof(Fairy), nameof(Ghost))]
    public void ANonBlockingRaceAndABlockingOne_SpawnedTogether_NeverBlock(string first, string second)
    {
        var session = Session();

        AssertSharesItsTile(session, SpawnOnTile(session, session.Catalogs.Definitions.Compose(RaceNamed(first), RaceNamed(second))));
    }

    [TestMethod]
    [DataRow(nameof(Ghost), nameof(Rat))]
    [DataRow(nameof(Rat), nameof(Ghost))]
    [DataRow(nameof(Ghost), nameof(Fairy))]
    [DataRow(nameof(Fairy), nameof(Ghost))]
    public void ANonBlockingRaceAndABlockingOne_TheSecondGained_NeverBlock(string first, string second)
    {
        var session = Session();
        var entityId = SpawnOnTile(session, session.Catalogs.Definitions.GetId(RaceNamed(first)));

        session.Internals.Factory.Apply(entityId, session.Catalogs.Definitions.GetId(RaceNamed(second)));

        AssertSharesItsTile(session, entityId);
    }

    [TestMethod]
    [DataRow(nameof(Ghost), nameof(Rat))]
    [DataRow(nameof(Rat), nameof(Ghost))]
    public void ForcedToBlock_AHybridWithANonBlockingRace_Blocks(string first, string second)
    {
        var session = Session();
        var entityId = SpawnOnTile(session, session.Catalogs.Definitions.Compose(RaceNamed(first), RaceNamed(second)));

        session.World.ForceBlockingComponents.Add(entityId, new ForceBlockingComponent());
        Assert.IsTrue(session.World.IsBlocking(entityId));

        var destination = new Vector3Int(Tile.X + 3, Tile.Y, Tile.Z);
        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(entityId, destination));
        Assert.AreEqual(entityId, session.World.GetEntityIdAt(destination));
    }

    [TestMethod]
    public void ForcedToBlock_ACreatureThatGainsGhost_KeepsItsTile()
    {
        var session = Session();
        var entityId = SpawnOnTile(session, session.Catalogs.Definitions.GetId(Rat.Id));
        session.World.ForceBlockingComponents.Add(entityId, new ForceBlockingComponent());

        session.Internals.Factory.Apply(entityId, session.Catalogs.Definitions.GetId(Ghost.Id));

        Assert.IsTrue(session.World.IsBlocking(entityId));
        Assert.AreEqual(entityId, session.World.GetEntityIdAt(Tile));
    }

    [TestMethod]
    public void ForcedToBlock_ACreatureThatShrinksToTiny_KeepsItsTile()
    {
        var session = Session();
        var entityId = SpawnOnTile(session, session.Catalogs.Definitions.GetId(Rat.Id));
        session.World.ForceBlockingComponents.Add(entityId, new ForceBlockingComponent());

        Assert.IsTrue(session.Internals.Factory.SizeChanges.TryChange(entityId, SizeChangeDirection.Shrink, expiresAtFrame: 600));

        Assert.IsTrue(session.World.IsBlocking(entityId));
        Assert.AreEqual(entityId, session.World.GetEntityIdAt(Tile));
    }

    [TestMethod]
    public void AChestThatGainsGhost_AndACreatureThatGainsTiny_FreeTheirTile()
    {
        foreach (var (spawned, gained) in new[] { (TreasureChest.Id, Ghost.Id), (Goblin.Id, Tiny.Id) })
        {
            var session = Session();
            var entityId = SpawnOnTile(session, session.Catalogs.Definitions.GetId(spawned));

            session.Internals.Factory.Apply(entityId, session.Catalogs.Definitions.GetId(gained));

            AssertSharesItsTile(session, entityId);
        }
    }
}
