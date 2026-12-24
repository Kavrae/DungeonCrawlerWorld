using Engine.Math;
using Game.Blueprints.Composites;
using Game.Blueprints.Objects;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Containers;

[TestClass]
public sealed class ContainerAccessTests
{
    private static readonly Vector3Int PlayerPosition = new(10, 10, (int)MapLayer.Ground);

    [TestMethod]
    [DataRow(1, MapLayer.Ground, ContainerAccessRefusal.None)]
    [DataRow(2, MapLayer.Ground, ContainerAccessRefusal.OutOfReach)]
    [DataRow(0, MapLayer.UnderGround, ContainerAccessRefusal.OutOfReach)]
    [DataRow(1, MapLayer.UnderGround, ContainerAccessRefusal.OutOfReach)]
    [DataRow(0, MapLayer.Flying, ContainerAccessRefusal.OutOfReach)]
    public void AContainer_IsReachedOnlyBesideItOnItsOwnLayer(int tilesEast, MapLayer layer, ContainerAccessRefusal expected)
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(PlayerPosition);
        var definitions = build.Context.Definitions;
        var player = build.Factory.Spawn(SpawnRequest.At(definitions.GetId(Player.Id), PlayerPosition) with { Seed = 1, Size = new Vector2Byte(1, 1) });
        var chest = build.Factory.Spawn(SpawnRequest.At(definitions.GetId(TreasureChest.Id), new Vector3Int(PlayerPosition.X + tilesEast, PlayerPosition.Y, (int)layer)) with { Seed = 1 });
        var access = new ContainerAccess(build.EcsContext.ComponentManager, build.Context.EntityKeys, build.Context.SimulationClock);

        Assert.AreEqual(expected, access.GetRefusal(player, chest));
    }
}
