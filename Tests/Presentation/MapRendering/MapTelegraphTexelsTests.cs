using Engine.Math;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapTelegraphTexelsTests
{
    private const int Layer = 0;

    private static readonly MapImageKey Key = new(new Point(20, 30), TileColumns: 14, TileRows: 12, TileSize: new Point(32, 32), Projection: ThreeQuarterTestView.Projection, MapLayer: Layer);

    private readonly FakeMapView _map = new();
    private readonly MapTelegraphTexels _texels;

    public MapTelegraphTexelsTests() => _texels = new MapTelegraphTexels(_map);

    private static Color Dodgeable(int depth, bool isDrawn = true) => SpriteEffectArea.TexelOf(depth, 0, 0, isDrawn);

    private static Color Undodgeable(int depth, bool isDrawn = true) => SpriteEffectArea.TexelOf(0, depth, 0, isDrawn);

    private static IEnumerable<Vector3Int> Square(int x, int y, int size) =>
        from offsetY in Enumerable.Range(0, size)
        from offsetX in Enumerable.Range(0, size)
        select new Vector3Int(x + offsetX, y + offsetY, Layer);

    private void Update(IMapSight? sight, params (IEnumerable<Vector3Int> Tiles, bool IsDodgeable)[] windups)
    {
        _texels.Begin(TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows), Layer);
        foreach (var (tiles, isDodgeable) in windups)
        {
            foreach (var tile in tiles)
            {
                _texels.Add(tile, isDodgeable);
            }
        }

        _texels.Update(Key, sight ?? FullMapSight.Instance);
    }

    [TestMethod]
    public void AWindup_IsItsOwnLook_ByWhetherItCanBeDodged()
    {
        Update(null, (Square(22, 32, 3), true), (Square(28, 32, 3), false));

        Assert.AreEqual(Dodgeable(1), _texels.TexelAt(22, 32));
        Assert.AreEqual(Dodgeable(2), _texels.TexelAt(23, 33));
        Assert.AreEqual(Undodgeable(1), _texels.TexelAt(28, 32));
        Assert.AreEqual(Undodgeable(2), _texels.TexelAt(29, 33));
        Assert.AreEqual(Color.Transparent, _texels.TexelAt(26, 33));
    }

    [TestMethod]
    public void OverlappingWindups_ShareAnOutline_OnlyWhenOfOneKind()
    {
        Update(null, (Square(22, 32, 3), true), (Square(24, 32, 3), true));
        Assert.AreEqual(Dodgeable(2), _texels.TexelAt(24, 33));

        Update(null, (Square(22, 32, 3), true), (Square(24, 32, 3), false));
        Assert.AreEqual(SpriteEffectArea.TexelOf(1, 1, 0, isDrawn: true), _texels.TexelAt(24, 33));
        Assert.AreEqual(Undodgeable(2), _texels.TexelAt(25, 33));
    }

    /// <summary>The player sees the caster or part of where it lands, so all of it is shown, its edge where the attack ends and not where sight does.</summary>
    [TestMethod]
    public void AWindupHalfOutOfSight_HasItsWholeEdge()
    {
        Update(new TestMapSight([], static tile => tile.X <= 23), (Square(22, 32, 3), true));

        Assert.AreEqual(Dodgeable(2), _texels.TexelAt(23, 33));
        Assert.AreEqual(Dodgeable(1), _texels.TexelAt(24, 33));
        Assert.AreEqual((22, 25), (_texels.DrawnTiles.RowMinX(33), _texels.DrawnTiles.RowMaxXExclusive(33)));
    }

    /// <summary>A wall beside a windup is no edge once the player knows of it; before that it looks like any other tile.</summary>
    [TestMethod]
    [DataRow(true, 2)]
    [DataRow(false, 1)]
    public void AWallBesideAWindup_IsNoEdge_OnlyWhenExplored(bool isExplored, int expectedDepth)
    {
        for (var y = 31; y <= 35; y++)
        {
            _map.AddWall(25, y, "wall");
        }

        Update(isExplored ? FullMapSight.Instance : new TestMapSight([], static tile => tile.X < 25), (Square(22, 32, 3), true));

        Assert.AreEqual(Dodgeable(expectedDepth), _texels.TexelAt(24, 33));
        Assert.AreEqual(0, _texels.TexelAt(25, 33).A);
    }

    [TestMethod]
    public void AWindupReachingPastTheGrid_HasNoEdgeAtTheGridsRim()
    {
        var rimX = Key.Scroll.X + Key.TileColumns - 1;

        Update(null, (Square(rimX - 2, 31, 9), true));

        Assert.AreEqual(Dodgeable(1), _texels.TexelAt(rimX - 2, 35));
        Assert.AreEqual(Dodgeable(3), _texels.TexelAt(rimX, 35));
        Assert.AreEqual(rimX + 1, _texels.DrawnTiles.RowMaxXExclusive(35));
    }

    [TestMethod]
    public void AWindupOffTheGridOrOnAnotherLayer_ShowsNothing()
    {
        Update(null, (Square(Key.Scroll.X - 2, 33, 2), true));
        Assert.IsFalse(_texels.HasAny);

        Update(null, (Square(200, 200, 2), true));
        Assert.IsFalse(_texels.HasAny);

        Update(null, ([new Vector3Int(24, 34, Layer + 1)], true));
        Assert.IsFalse(_texels.HasAny);
    }

    [TestMethod]
    public void TheSameWindups_RebuildNothing_AndAMovedOneDoes_AndNoneClearsThem()
    {
        Update(null, (Square(22, 32, 3), true));
        Update(null, (Square(22, 32, 3), true));
        Assert.AreEqual(1, _texels.BuildCount);

        Update(null, (Square(23, 32, 3), true));
        Assert.AreEqual(2, _texels.BuildCount);
        Assert.AreEqual(Color.Transparent, _texels.TexelAt(22, 33));

        Update(null);
        Assert.IsFalse(_texels.HasAny);

        Update(null, (Square(23, 32, 3), true));
        Assert.IsTrue(_texels.HasAny);
    }
}
