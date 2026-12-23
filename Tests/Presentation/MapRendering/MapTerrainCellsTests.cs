using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapTerrainCellsTests
{
    private const string Stone = "stone";
    private const string Brick = "brick";
    private const string Plain = "plain";

    private static readonly Point Scroll = new(0, 0);

    /// <summary>A wall entry whose sixteen top pieces and four face pieces are each a different cell, so the piece drawn names the mask that picked it.</summary>
    private static SpriteManifestEntry LinkedWall(string name, int row) =>
        new(
            name,
            [.. Enumerable.Range(0, 4).Select(mask => (SpriteManifestCell?)TestSpriteSheets.Cell("sheet.png", mask, row))],
            Linking: SpriteLinking.Horizontal,
            Top: new SpriteManifestPart([.. Enumerable.Range(0, 16).Select(mask => (SpriteManifestCell?)TestSpriteSheets.Cell("sheet.png", mask, row + 1))], Linking: SpriteLinking.Cardinal));

    private static readonly SpriteManifestResolver Sprites = new(SpriteManifest.FromEntries(WithIds(
    [
        LinkedWall(Stone, 0),
        LinkedWall(Brick, 2),
        new SpriteManifestEntry(Plain, [TestSpriteSheets.Cell("sheet.png", 0, 9)]),
    ]), TestSpriteSheets.Of("sheet.png"), new ThreeQuarterProjection().PlacementRules));

    private static IEnumerable<SpriteManifestEntry> WithIds(IEnumerable<SpriteManifestEntry> entries) =>
        entries.Select(entry => entry with { Id = SpriteManifestEntry.IdFor(entry.Name) });

    private static MapTerrainCells Read(FakeMapView map)
    {
        var cells = new MapTerrainCells(map, Sprites);
        cells.Read(TestRegions.Around(Scroll, 20, 20, MapTerrainCells.OverscanFor(ThreeQuarterTestView.ReachBox)), mapLayer: 0);
        return cells;
    }

    private static int TopMaskDrawn(MapTerrainCells cells, int x, int y)
    {
        Assert.IsTrue(cells.TryGetTop(x, y, out var top, out _));
        return top.Sprite!.Value.SourceRectangle.X / 16;
    }

    private static int FaceMaskDrawn(MapTerrainCells cells, int x, int y)
    {
        Assert.IsTrue(cells.TryGetFace(x, y, out var face));
        return face.Sprite!.Value.SourceRectangle.X / 16;
    }

    [TestMethod]
    public void TopMasks_AWallRun_JoinEachTopToItsSameGroupNeighbours()
    {
        var map = new FakeMapView();
        map.AddWall(3, 5, Stone);
        map.AddWall(4, 5, Stone);
        map.AddWall(5, 5, Stone);
        map.AddWall(4, 6, Stone);

        var cells = Read(map);

        Assert.AreEqual(SpriteLinks.East, TopMaskDrawn(cells, 3, 5));
        Assert.AreEqual(SpriteLinks.East | SpriteLinks.West | SpriteLinks.South, TopMaskDrawn(cells, 4, 5));
        Assert.AreEqual(SpriteLinks.West, TopMaskDrawn(cells, 5, 5));
        Assert.AreEqual(SpriteLinks.North, TopMaskDrawn(cells, 4, 6));
    }

    [TestMethod]
    public void TopMasks_ACornerAndALonePillar()
    {
        var map = new FakeMapView();
        map.AddWall(10, 10, Stone);
        map.AddWall(11, 10, Stone);
        map.AddWall(10, 11, Stone);
        map.AddWall(15, 15, Stone);

        var cells = Read(map);

        Assert.AreEqual(SpriteLinks.East | SpriteLinks.South, TopMaskDrawn(cells, 10, 10));
        Assert.AreEqual(0, TopMaskDrawn(cells, 15, 15));
    }

    [TestMethod]
    public void TopMasks_AStructureInAnotherLinkGroup_DoesNotJoin()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, Stone);
        map.AddWall(5, 5, Brick);

        var cells = Read(map);

        Assert.AreEqual(0, TopMaskDrawn(cells, 4, 5));
    }

    [TestMethod]
    public void TopMasks_AnExplicitLinkGroup_JoinsDifferentSprites()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, Stone, linkGroup: "masonry");
        map.AddWall(5, 5, Brick, linkGroup: "masonry");

        var cells = Read(map);

        Assert.AreEqual(SpriteLinks.East, TopMaskDrawn(cells, 4, 5));
    }

    [TestMethod]
    public void TopMasks_AnOffMapNeighbour_Joins()
    {
        var map = new FakeMapView();
        map.AddWall(0, 5, Stone);

        var cells = Read(map);

        Assert.AreEqual(SpriteLinks.West, TopMaskDrawn(cells, 0, 5));
    }

    [TestMethod]
    public void TopMasks_AreReadFromTheWallsOwnNeighbours_NotFromTheTileItsTopIsDrawnOn()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, Stone);
        map.AddWall(4, 3, Stone);
        map.AddWall(3, 4, Stone);

        var cells = Read(map);

        Assert.AreEqual(0, TopMaskDrawn(cells, 4, 5));
    }

    [TestMethod]
    public void FaceMasks_AWallRunsFaces_AreLeftEndMiddleRightEnd_AndALoneWallsIsStandalone()
    {
        var map = new FakeMapView();
        map.AddWall(3, 5, Stone);
        map.AddWall(4, 5, Stone);
        map.AddWall(5, 5, Stone);
        map.AddWall(8, 2, Stone);

        var cells = Read(map);

        Assert.AreEqual(SpriteLinks.HorizontalEast, FaceMaskDrawn(cells, 3, 5));
        Assert.AreEqual(SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest, FaceMaskDrawn(cells, 4, 5));
        Assert.AreEqual(SpriteLinks.HorizontalWest, FaceMaskDrawn(cells, 5, 5));
        Assert.AreEqual(SpriteLinks.Standalone, FaceMaskDrawn(cells, 8, 2));
    }

    [TestMethod]
    public void AWallWithNoTop_HasNone_AndItsFaceIsItsPlainPicture()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, Plain);

        var cells = Read(map);

        Assert.IsFalse(cells.TryGetTop(4, 5, out _, out _));
        Assert.IsTrue(cells.TryGetFace(4, 5, out var face));
        Assert.AreEqual(9 * 16, face.Sprite!.Value.SourceRectangle.Y);
    }

    [TestMethod]
    public void AWallWhoseSpriteTheManifestLacks_DrawsItsGlyph()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, "not-in-the-manifest");

        var cells = Read(map);

        Assert.IsTrue(cells.TryGetFace(4, 5, out var face));
        Assert.IsNull(face.Sprite);
        Assert.AreEqual("#", face.Glyph);
        Assert.IsFalse(cells.TryGetTop(4, 5, out _, out _));
    }

    [TestMethod]
    public void HasStructure_AndIsOnMap_FollowTheCopiedCells()
    {
        var map = new FakeMapView();
        map.AddWall(4, 5, Stone);

        var cells = Read(map);

        Assert.IsTrue(cells.HasStructure(4, 5));
        Assert.IsFalse(cells.HasStructure(5, 5));
        Assert.IsTrue(cells.IsOnMap(0, 0));
        Assert.IsFalse(cells.IsOnMap(-1, 0));
    }

    [TestMethod]
    public void TheThreeQuarterRead_ReachesAsFarAsItAlwaysHas()
    {
        Assert.AreEqual(new TileOverscan(5, 3, 5, 4), MapTerrainCells.OverscanFor(ThreeQuarterProjection.ViewReachBox));
    }

    [TestMethod]
    [DataRow(2, 2, 0)]
    [DataRow(0, 1, 2)]
    [DataRow(1, 0, 3)]
    public void TheRead_HoldsTheWallWalk_AndAWallPictureReachingOutOfIt(int rowsAbove, int columnsBeside, int rowsBelow)
    {
        var reach = new SpriteReachBox(rowsAbove, columnsBeside, rowsBelow);
        var walk = TileOverscan.Reaching(reach);
        var read = MapTerrainCells.OverscanFor(reach);

        Assert.IsGreaterThanOrEqualTo(walk.Left + columnsBeside + 1, read.Left, "left");
        Assert.IsGreaterThanOrEqualTo(walk.Right + columnsBeside + 1, read.Right, "right");
        Assert.IsGreaterThanOrEqualTo(walk.Above + rowsAbove + 1, read.Above, "above");
        Assert.IsGreaterThanOrEqualTo(walk.Below + rowsBelow + 1, read.Below, "below");
    }
}
