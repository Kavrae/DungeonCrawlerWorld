using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;
using Presentation.Rendering;
using SpriteFormat;
using UIEngine.Rendering;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapWallPlanTests
{
    private const int GridColumns = 20;
    private const int GridRows = 10;
    private static readonly Point Scroll = new(10, 10);

    /// <summary>A wall with a one-row face and no top.</summary>
    private const string FaceOnly = "face-only";

    /// <summary>A wall with a one-row face and a top.</summary>
    private const string FaceAndTop = "face-and-top";

    /// <summary>A wall with a two-row face (16x32 at 16 pixels per tile) and a top.</summary>
    private const string TwoRowFaceAndTop = "two-row-face-and-top";

    private static readonly SpriteSheetRecord Sheet = TestSpriteSheets.Sheet("sheet.png");
    private static readonly SpriteManifestCell FaceCell = TestSpriteSheets.Cell("sheet.png", 0, 0);
    private static readonly SpriteManifestCell TwoRowFaceCell = TestSpriteSheets.Cell("sheet.png", 1, 0, RowSpan: 2);
    private static readonly SpriteManifestCell TopCell = TestSpriteSheets.Cell("sheet.png", 2, 0);

    private static readonly SpriteManifestPart TopPart = new([.. Enumerable.Repeat<SpriteManifestCell?>(TopCell, 16)], Linking: SpriteLinking.Cardinal);

    private static readonly SpriteManifestResolver Sprites = new(SpriteManifest.FromEntries(WithIds(
    [
        new SpriteManifestEntry(FaceOnly, [FaceCell]),
        new SpriteManifestEntry(FaceAndTop, [FaceCell], Top: TopPart),
        new SpriteManifestEntry(TwoRowFaceAndTop, [TwoRowFaceCell], PixelsPerTile: 16, Top: TopPart),
    ]), TestSpriteSheets.Of(Sheet), new ThreeQuarterProjection().PlacementRules));

    private static IEnumerable<SpriteManifestEntry> WithIds(IEnumerable<SpriteManifestEntry> entries) =>
        entries.Select(entry => entry with { Id = SpriteManifestEntry.IdFor(entry.Name) });

    private static readonly MapVisual Face = new(SpriteManifestResolver.ToSpriteView(FaceCell, Sheet, placement: null), "#", Color.Gray);
    private static readonly MapVisual TwoRowFace = new(SpriteManifestResolver.ToSpriteView(TwoRowFaceCell, Sheet, new SpritePlacement(16, 8, 32)), "#", Color.Gray);
    private static readonly MapVisual Top = new(SpriteManifestResolver.ToSpriteView(TopCell, Sheet, placement: null), string.Empty, default);

    private static MapWallPlan Plan(FakeMapView map, Point? scroll = null, ITileProjection? projection = null)
    {
        var cells = new MapTerrainCells(map, Sprites);
        cells.Read(TestRegions.Around(scroll ?? Scroll, GridColumns, GridRows, MapTerrainCells.OverscanFor(ThreeQuarterProjection.ViewReachBox)), mapLayer: 0);
        var plan = new MapWallPlan();
        plan.Plan(cells, TestRegions.Around(scroll ?? Scroll, GridColumns, GridRows, TileOverscan.Reaching(ThreeQuarterProjection.ViewReachBox)), projection ?? new ThreeQuarterProjection());
        return plan;
    }

    private static MapOverhang Piece(int wallX, int wallY, int anchorY, MapVisual visual, bool isTop) =>
        new(wallX, wallY, wallX, anchorY, visual, isTop);

    /// <summary>pieces without what cutting them low reads, which its own tests check.</summary>
    private static MapOverhang[] Bare(ReadOnlySpan<MapOverhang> pieces) => [.. pieces.ToArray().Select(static piece => piece with { IsUnderTop = false, HiddenTile = null })];

    [TestMethod]
    public void Plan_AWallUnderOpenFloor_HasItsTopLive_AndItsOneRowFaceCached()
    {
        var map = new FakeMapView();
        map.AddWall(15, 15, FaceAndTop);

        var plan = Plan(map);

        CollectionAssert.AreEqual(new[] { Piece(15, 15, 15, Face, isTop: false) }, Bare(plan.CachedPieces));
        CollectionAssert.AreEqual(new[] { Piece(15, 15, 14, Top, isTop: true) }, Bare(plan.Overhangs));
    }

    [TestMethod]
    public void Plan_WhereBandsAreNotRows_PlansNoFaceOrTop()
    {
        var map = new FakeMapView();
        map.AddWall(15, 15, FaceAndTop);

        var plan = Plan(map, projection: new IsometricProjection());

        Assert.IsEmpty(Bare(plan.CachedPieces));
        Assert.IsEmpty(Bare(plan.Overhangs));
    }

    [TestMethod]
    public void Plan_AThickWall_ShowsTopsWithOneFaceRow_TheInnerTopCached()
    {
        var map = new FakeMapView();
        map.AddWall(15, 14, FaceAndTop);
        map.AddWall(15, 15, FaceAndTop);

        var plan = Plan(map);

        CollectionAssert.AreEqual(new[] { Piece(15, 15, 15, Face, isTop: false), Piece(15, 15, 14, Top, isTop: true) }, Bare(plan.CachedPieces));
        CollectionAssert.AreEqual(new[] { Piece(15, 14, 13, Top, isTop: true) }, Bare(plan.Overhangs));
    }

    [TestMethod]
    public void Plan_AWallUnderAnOffMapTile_HasItsTopCached()
    {
        var map = new FakeMapView();
        map.AddWall(5, 0, FaceAndTop);

        var plan = Plan(map, new Point(0, 0));

        Assert.IsEmpty(Bare(plan.Overhangs));
        CollectionAssert.Contains(Bare(plan.CachedPieces), Piece(5, 0, -1, Top, isTop: true));
    }

    [TestMethod]
    public void Plan_ATwoRowFaceWithOpenFloorAbove_IsLive_AndItsTopIsRaisedAboveIt()
    {
        var map = new FakeMapView();
        map.AddWall(15, 15, TwoRowFaceAndTop);

        var plan = Plan(map);

        Assert.IsEmpty(Bare(plan.CachedPieces));
        CollectionAssert.AreEqual(new[] { Piece(15, 15, 15, TwoRowFace, isTop: false), Piece(15, 15, 13, Top, isTop: true) }, Bare(plan.Overhangs));
    }

    [TestMethod]
    public void Plan_ATwoRowFaceUnderAnotherWall_IsCached()
    {
        var map = new FakeMapView();
        map.AddWall(15, 14, TwoRowFaceAndTop);
        map.AddWall(15, 15, TwoRowFaceAndTop);

        var plan = Plan(map);

        CollectionAssert.Contains(Bare(plan.CachedPieces), Piece(15, 15, 15, TwoRowFace, isTop: false));
    }

    [TestMethod]
    public void Plan_ATopIsRaisedByItsFacesHeight_WhetherOrNotItsTileDrawsAFace()
    {
        var map = new FakeMapView();
        map.AddWall(15, 14, TwoRowFaceAndTop);
        map.AddWall(15, 15, TwoRowFaceAndTop);

        var tops = Plan(map) is var plan ? Bare(plan.CachedPieces).Concat(Bare(plan.Overhangs)).Where(piece => piece.IsTop).ToList() : [];

        CollectionAssert.AreEquivalent(new[] { Piece(15, 14, 12, Top, isTop: true), Piece(15, 15, 13, Top, isTop: true) }, tops);
    }

    [TestMethod]
    public void Plan_AWallWithNoTop_DrawsItsFaceOnEveryTile()
    {
        var map = new FakeMapView();
        map.AddWall(15, 14, FaceOnly);
        map.AddWall(15, 15, FaceOnly);

        var plan = Plan(map);

        CollectionAssert.AreEquivalent(new[] { Piece(15, 14, 14, Face, isTop: false), Piece(15, 15, 15, Face, isTop: false) }, Bare(plan.CachedPieces));
        Assert.IsEmpty(Bare(plan.Overhangs));
    }

    [TestMethod]
    public void Plan_CachedTops_ComeAfterEveryCachedFace()
    {
        var map = new FakeMapView();
        for (var x = 12; x <= 14; x++)
        {
            map.AddWall(x, 14, FaceAndTop);
            map.AddWall(x, 15, FaceAndTop);
        }

        var cached = Plan(map).CachedPieces.ToArray();

        var lastFace = cached.ToList().FindLastIndex(piece => !piece.IsTop);
        var firstTop = cached.ToList().FindIndex(piece => piece.IsTop);
        Assert.IsLessThan(firstTop, lastFace);
    }

    [TestMethod]
    [DataRow(21, true)]
    [DataRow(22, false)]
    public void Plan_AWallBelowTheGrid_IsPlannedOnlyWithinTheOverscan(int wallY, bool expected)
    {
        var map = new FakeMapView();
        map.AddWall(15, wallY, TwoRowFaceAndTop);

        var plan = Plan(map);

        Assert.AreEqual(expected, plan.Overhangs.ToArray().Concat(Bare(plan.CachedPieces)).Any(piece => piece.WallY == wallY));
    }

    [TestMethod]
    public void Plan_ALivePiece_NamesTheTileItHides_AndAFaceWhetherATopIsOverIt()
    {
        var map = new FakeMapView();
        map.AddWall(12, 15, TwoRowFaceAndTop);
        map.AddWall(15, 15, FaceAndTop);
        map.AddWall(18, 15, FaceOnly);

        var plan = Plan(map);

        var twoRowFace = plan.Overhangs.ToArray().Single(static piece => !piece.IsTop);
        Assert.IsTrue(twoRowFace.IsUnderTop);
        Assert.AreEqual(new Point(12, 14), twoRowFace.HiddenTile);
        Assert.AreEqual(new Point(15, 14), plan.Overhangs.ToArray().Single(static piece => piece.IsTop && piece.WallX == 15).HiddenTile);
        Assert.IsFalse(plan.CachedPieces.ToArray().Single(static piece => piece.WallX == 18).IsUnderTop);
    }

    [TestMethod]
    public void Plan_ATwoRowFaceIsLive_SoItsTopIs_EvenOverWalls()
    {
        var map = new FakeMapView();
        map.AddWall(15, 13, FaceAndTop);
        map.AddWall(15, 15, TwoRowFaceAndTop);

        var top = Plan(map).Overhangs.ToArray().Single(static piece => piece.IsTop && piece.WallY == 15);

        Assert.IsNull(top.HiddenTile);
    }
}
