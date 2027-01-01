using Engine.Math;
using Engine.Tiles;

namespace Cadence.Tests.EngineTests.Math;

[TestClass]
public sealed class FootprintVisibilityTests
{
    private sealed class Walls(params (int X, int Y)[] tiles) : ISightBlockers
    {
        public HashSet<(int X, int Y)> Tiles { get; } = [.. tiles];

        public int Version => 0;

        public bool BlocksSight(int x, int y, int z) => Tiles.Contains((x, y));
    }

    private static Vector3Int Tile(int x, int y) => new(x, y, 0);

    private static Vector2Byte Size(int width, int height) => new((byte)width, (byte)height);

    private static Walls RandomWallsAroundFootprint(int seed, int width, int height, int extent, double density)
    {
        var random = new Random(seed);
        var walls = new Walls();
        for (var x = -extent; x < width + extent; x++)
        {
            for (var y = -extent; y < height + extent; y++)
            {
                var onFootprint = x >= 0 && x < width && y >= 0 && y < height;
                if (!onFootprint && random.NextDouble() < density)
                {
                    walls.Tiles.Add((x, y));
                }
            }
        }

        return walls;
    }

    [TestMethod]
    [DataRow(1, 1, 1, 0.2)]
    [DataRow(2, 2, 2, 0.15)]
    [DataRow(2, 2, 3, 0.35)]
    [DataRow(3, 3, 4, 0.2)]
    [DataRow(3, 3, 5, 0.45)]
    [DataRow(2, 3, 6, 0.25)]
    [DataRow(5, 2, 7, 0.3)]
    [DataRow(4, 4, 8, 0.2)]
    [DataRow(6, 6, 9, 0.35)]
    public void AgreesWithIsVisibleFromFootprint_ForEveryTileOfItsRectangle(int width, int height, int seed, double density)
    {
        const int Radius = 9;
        var walls = RandomWallsAroundFootprint(seed, width, height, Radius + 2, density);
        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(width, height), Radius, walls, visible);

        Assert.AreEqual((-Radius, -Radius, width + (2 * Radius), height + (2 * Radius)), (visible.MinX, visible.MinY, visible.Width, visible.Height));
        for (var x = -Radius - 1; x <= width + Radius; x++)
        {
            for (var y = -Radius - 1; y <= height + Radius; y++)
            {
                var tile = Tile(x, y);
                var insideRectangle = x >= -Radius && x < width + Radius && y >= -Radius && y < height + Radius;
                var expected = insideRectangle && LineOfSight.IsVisibleFromFootprint(Tile(0, 0), Size(width, height), tile, walls);
                Assert.AreEqual(expected, visible.IsVisible(tile), $"{tile} from a {width}x{height} footprint");
            }
        }
    }

    [TestMethod]
    public void OneTile_SeesWhatComputeVisibleSees()
    {
        const int Radius = 12;
        var walls = RandomWallsAroundFootprint(seed: 21, width: 1, height: 1, Radius + 1, density: 0.3);
        var expected = new HashSet<Vector3Int>();
        var visible = new TileVisibility();

        LineOfSight.ComputeVisible(Tile(0, 0), Radius, walls, expected);
        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(1, 1), Radius, walls, visible);

        Assert.AreEqual(expected.Count, visible.Count);
        foreach (var tile in expected)
        {
            Assert.IsTrue(visible.IsVisible(tile), $"{tile}");
        }
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(4, 2)]
    public void OpenGround_SeesTheWholeRectangle(int width, int height)
    {
        const int Radius = 6;
        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(10, -4), Size(width, height), Radius, new Walls(), visible);

        Assert.AreEqual((width + (2 * Radius)) * (height + (2 * Radius)), visible.Count);
    }

    [TestMethod]
    public void AWideCreature_PeeksPastAPillarThatHidesTheTileFromItsMiddle()
    {
        var walls = new Walls((3, 1));
        var oneTile = new TileVisibility();
        var threeByThree = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(2, 1), Size(1, 1), 5, walls, oneTile);
        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(3, 3), 5, walls, threeByThree);

        Assert.IsFalse(oneTile.IsVisible(Tile(5, 1)));
        Assert.IsTrue(threeByThree.IsVisible(Tile(5, 1)));
        Assert.IsTrue(threeByThree.IsVisible(Tile(3, 1)), "the pillar itself is seen");
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(3, 3)]
    public void BoxedIn_SeesItsFootprintAndTheWallsBesideIt_NotTheCornersOrPast(int width, int height)
    {
        var walls = new Walls();
        for (var x = -1; x <= width; x++)
        {
            for (var y = -1; y <= height; y++)
            {
                if (x < 0 || x >= width || y < 0 || y >= height)
                {
                    walls.Tiles.Add((x, y));
                }
            }
        }

        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(width, height), 8, walls, visible);

        Assert.AreEqual(((width + 2) * (height + 2)) - 4, visible.Count);
        Assert.IsFalse(visible.IsVisible(Tile(-1, -1)));
        Assert.IsFalse(visible.IsVisible(Tile(-2, 0)));
    }

    [TestMethod]
    public void RadiusZero_SeesOnlyTheFootprint()
    {
        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(4, 4), Size(2, 2), 0, new Walls(), visible);

        Assert.AreEqual(4, visible.Count);
        Assert.IsTrue(visible.IsVisible(Tile(5, 5)));
        Assert.IsFalse(visible.IsVisible(Tile(6, 5)));
    }

    [TestMethod]
    public void AnotherLayer_IsNeverVisible()
    {
        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(new Vector3Int(0, 0, 1), Size(1, 1), 4, new Walls(), visible);

        Assert.IsTrue(visible.IsVisible(new Vector3Int(2, 2, 1)));
        Assert.IsFalse(visible.IsVisible(new Vector3Int(2, 2, 0)));
    }

    [TestMethod]
    public void Refilling_ForgetsTheLastViewer()
    {
        var visible = new TileVisibility();

        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(3, 3), 10, new Walls(), visible);
        LineOfSight.ComputeVisibleFromFootprint(Tile(100, 100), Size(1, 1), 2, new Walls(), visible);

        Assert.AreEqual(25, visible.Count);
        Assert.IsFalse(visible.IsVisible(Tile(1, 1)));
        Assert.IsTrue(visible.IsVisible(Tile(102, 98)));
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    public void Refilling_AllocatesNothing_OnceWarm(int width, int height)
    {
        const int Radius = 40;
        var walls = RandomWallsAroundFootprint(seed: 5, width, height, Radius + 2, density: 0.25);
        var visible = new TileVisibility();
        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(width, height), Radius, walls, visible);
        LineOfSight.ComputeVisibleFromFootprint(Tile(1, 0), Size(width, height), Radius, walls, visible);

        var before = GC.GetAllocatedBytesForCurrentThread();
        LineOfSight.ComputeVisibleFromFootprint(Tile(0, 0), Size(width, height), Radius, walls, visible);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
    }
}
