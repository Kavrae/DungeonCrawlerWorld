using Engine.Math;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.World;

[TestClass]
public sealed class MapSightBlockingTests
{
    private static readonly TerrainRegistry Terrain = TestContent.TerrainRegistry();

    private static TerrainCell StoneWall => new(Terrain.GetId(BuiltInTerrainIds.StoneWall));

    [TestMethod]
    public void BlocksSight_WallsOffTheMapAndOpenFloor_AnswerAsTheStructuresSay()
    {
        var map = new Map(new Vector3Int(8, 8, 2));
        map.SetStructure(new Vector3Int(3, 3, 0), StoneWall);

        Assert.IsTrue(map.BlocksSight(3, 3, 0, Terrain));
        Assert.IsFalse(map.BlocksSight(3, 3, 1, Terrain));
        Assert.IsFalse(map.BlocksSight(4, 3, 0, Terrain));
        Assert.IsTrue(map.BlocksSight(-1, 3, 0, Terrain));
        Assert.IsTrue(map.BlocksSight(8, 3, 0, Terrain));
        Assert.IsTrue(map.BlocksSight(3, 3, 2, Terrain));
    }

    [TestMethod]
    public void SetStructure_AfterTheBitsAreBuilt_BuildingAndRemovingAWallShowsAtOnce()
    {
        var map = new Map(new Vector3Int(8, 8, 1));
        Assert.IsFalse(map.BlocksSight(5, 2, 0, Terrain));

        map.SetStructure(new Vector3Int(5, 2, 0), StoneWall);
        Assert.IsTrue(map.BlocksSight(5, 2, 0, Terrain));

        map.SetStructure(new Vector3Int(5, 2, 0), new TerrainCell(TerrainRegistry.None));
        Assert.IsFalse(map.BlocksSight(5, 2, 0, Terrain));
    }

    [TestMethod]
    public void LoadNeighborhood_OverALoadedOne_ItsWallsReplaceTheOldBits()
    {
        var map = new Map(new Vector3Int(8, 8, 1));
        map.SetStructure(new Vector3Int(1, 1, 0), StoneWall);
        Assert.IsTrue(map.BlocksSight(1, 1, 0, Terrain));

        var layout = map.CreateLayout(0, 0, layoutSeed: 3);
        layout.SetStructure(new Vector3Int(6, 6, 0), StoneWall);
        map.LoadNeighborhood(layout);

        Assert.IsFalse(map.BlocksSight(1, 1, 0, Terrain));
        Assert.IsTrue(map.BlocksSight(6, 6, 0, Terrain));
    }
}
